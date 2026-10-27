using Totem.Common.Extension;

namespace Totem.API.Controllers
{
    /// <summary>Cookies da sessao do web: gravados no login e no refresh, apagados no logout e na troca de senha.</summary>
    public static class AuthCookies
    {
        // O cookie do refresh token so trafega para o RefreshTokenController.
        public const string CookiePath = "/api/totem/RefreshToken";

        /// <summary>
        /// Grava o JWT e o refresh token. O user_id so vai quando informado (login): o refresh nao o regrava,
        /// entao a sessao do web dura ate RefreshTokenExpirationHours depois do login.
        /// </summary>
        public static void Write(HttpResponse response, string jwt, Guid refreshToken, Guid? userId, JwtSettings settings, bool secure)
        {
            response.Cookies.Append("access_token", jwt, Options(secure, DateTimeOffset.UtcNow.AddHours(settings.ExpirationTime)));

            // Ate o ff93257 o refresh gravava o cookie na raiz. O navegador manda os dois e o ASP.NET le o da raiz,
            // entao um cookie antigo e revogado escondia o novo. O Delete vem antes: ele tambem tira da resposta o
            // Set-Cookie de mesmo nome gravado antes. Pode sair quando nenhum navegador tiver mais o da raiz.
            var sessionExpiry = DateTimeOffset.UtcNow.AddHours(settings.RefreshTokenExpirationHours);
            response.Cookies.Delete("refresh_token", Options(secure));
            response.Cookies.Append("refresh_token", refreshToken.ToString(), Options(secure, sessionExpiry, CookiePath));

            if (userId is Guid id)
                response.Cookies.Append("user_id", id.ToString(), Options(secure, sessionExpiry));
        }

        public static void Clear(HttpResponse response, bool secure)
        {
            response.Cookies.Delete("access_token", Options(secure));
            response.Cookies.Delete("user_id", Options(secure));
            // A raiz antes do path restrito: o Delete tira da resposta os Set-Cookie de mesmo nome com o path dele.
            response.Cookies.Delete("refresh_token", Options(secure));
            response.Cookies.Delete("refresh_token", Options(secure, path: CookiePath));
        }

        // Fora de Development os cookies de sessao so trafegam sobre HTTPS.
        private static CookieOptions Options(bool secure, DateTimeOffset? expires = null, string path = "/") => new()
        {
            HttpOnly = true,
            Secure = secure,
            SameSite = SameSiteMode.Lax,
            Expires = expires,
            Path = path
        };
    }
}
