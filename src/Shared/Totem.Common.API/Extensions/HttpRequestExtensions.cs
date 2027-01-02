using Microsoft.AspNetCore.Http;

namespace Totem.Common.API.Extensions
{
    public static class HttpRequestExtensions
    {
        /// <summary>
        /// O app mobile se identifica pelo cabecalho X-Client-Type. Outro site nao consegue manda-lo: cabecalho
        /// customizado exige preflight de CORS, que recusa origens fora do AllowedOrigins.
        /// </summary>
        public static bool IsMobileClient(this HttpRequest request) =>
            request.Headers.TryGetValue("X-Client-Type", out var clientType) &&
            clientType.ToString().Equals("mobile", StringComparison.OrdinalIgnoreCase);
    }
}
