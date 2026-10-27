using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;
using Totem.Common.API.Extensions;
using Totem.Domain.Models.RefreshTokenModels;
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
        public async Task<IActionResult> RefreshToken([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RefreshTokenRequest? request)
        {
            // O mobile guarda a sessao no aparelho e manda no corpo; o web manda nos cookies.
            var isMobile = Request.IsMobileClient();
            Guid userId, tokenId;
            if (isMobile)
            {
                userId = request?.UserId ?? Guid.Empty;
                tokenId = request?.RefreshToken ?? Guid.Empty;
            }
            else
            {
                // TryParse que falha deixa Guid.Empty.
                Guid.TryParse(Request.Cookies["user_id"], out userId);
                Guid.TryParse(Request.Cookies["refresh_token"], out tokenId);
            }

            if (userId == Guid.Empty || tokenId == Guid.Empty)
                return Unauthorized();

            var result = await _refreshTokenService.RefreshTokenAsync(userId, tokenId);

            if (!result.result.Success) return CustomResponse(result.result);

            // Os tokens so vao no corpo para o mobile; no web ficam nos cookies HttpOnly, fora do alcance do JavaScript.
            if (isMobile)
                return CustomResponse((result.result, result.data));

            AuthCookies.Write(Response, result.data.Jwt, result.data.RefreshToken, userId: null, _jwtSettings, secure: !_environment.IsDevelopment());

            return CustomResponse((result.result, result.data.UserView));
        }
    }
}
