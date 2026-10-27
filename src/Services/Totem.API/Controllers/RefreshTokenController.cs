using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Totem.Common.Extension;
using Totem.Application.Services.RefreshTokenServices;
using Totem.Common.API.Controller;
using Totem.Common.Domain.Notification;

namespace Totem.API.Controllers
{
    [Route("api/totem/[controller]")]
    public class RefreshTokenController : MainController
    {
        // O cookie do refresh token so trafega para este controller.
        public const string CookiePath = "/api/totem/RefreshToken";

        private readonly IRefreshTokenService _refreshTokenService;
        private readonly IWebHostEnvironment _environment;
        private readonly JwtSettings _jwtSettings;

        public RefreshTokenController(INotificator notificador, IRefreshTokenService refreshTokenService, IWebHostEnvironment environment, IOptions<JwtSettings> jwtSettings) : base(notificador)
        {
            _refreshTokenService = refreshTokenService;
            _environment = environment;
            _jwtSettings = jwtSettings.Value;
        }

        // Fora do anti-CSRF: o token anti-CSRF fica preso ao usuario logado e o refresh chega anonimo (JWT vencido),
        // entao a validacao sempre falhava. Sem risco: os cookies SameSite=Lax nao vao em POST de outro site, o CORS
        // impede ler a resposta, e um refresh forjado so renovaria a sessao da propria vitima.
        [AllowAnonymous]
        [IgnoreAntiforgeryToken]
        [HttpPost("refresh")]
        public async Task<IActionResult> RefreshToken()
        {
            var userIdCookie = Request.Cookies["user_id"];
            var refreshTokenCookie = Request.Cookies["refresh_token"];

            if (string.IsNullOrWhiteSpace(userIdCookie) || !Guid.TryParse(userIdCookie, out var userId))
                return Unauthorized();

            if (string.IsNullOrWhiteSpace(refreshTokenCookie) || !Guid.TryParse(refreshTokenCookie, out var tokenId))
                return Unauthorized();

            var result = await _refreshTokenService.RefreshTokenAsync(userId, tokenId);

            if (!result.result.Success) return CustomResponse(result.result);

            // Fora de Development os cookies de sessao so trafegam sobre HTTPS.
            var secure = !_environment.IsDevelopment();

            Response.Cookies.Append("access_token", result.data.Jwt, new CookieOptions
            {
                HttpOnly = true,
                Secure = secure,
                SameSite = SameSiteMode.Lax,
                Expires = DateTimeOffset.UtcNow.AddHours(1)
            });
            // Ate esta versao o refresh gravava o cookie na raiz. O navegador manda os dois e o ASP.NET le o da raiz,
            // entao um cookie antigo e revogado escondia o novo. O Delete vem antes: ele tambem tira da resposta o
            // Set-Cookie de mesmo nome gravado antes. Pode sair quando nenhum navegador tiver mais o da raiz (8h).
            Response.Cookies.Delete("refresh_token", new CookieOptions { HttpOnly = true, Secure = secure, SameSite = SameSiteMode.Lax });
            Response.Cookies.Append("refresh_token", result.data.RefreshToken.ToString(), new CookieOptions
            {
                HttpOnly = true,
                Secure = secure,
                SameSite = SameSiteMode.Lax,
                Expires = DateTimeOffset.UtcNow.AddHours(_jwtSettings.RefreshTokenExpirationHours),
                Path = CookiePath
            });

            return CustomResponse((result.result, result.data.UserView));
        }
    }
}
