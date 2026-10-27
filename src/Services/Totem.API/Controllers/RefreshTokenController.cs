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

            AuthCookies.Write(Response, result.data.Jwt, result.data.RefreshToken, userId: null, _jwtSettings, secure: !_environment.IsDevelopment());

            return CustomResponse((result.result, result.data.UserView));
        }
    }
}
