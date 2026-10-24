using System.Security.Claims;

namespace Totem.SharedKernel.Services
{
	public interface IIdentityIntegrationService
	{
		Task<bool> IsActiveUserAsync(Guid userId);
		/// <summary>A sessao do JWT ainda vale: o usuario existe, esta ativo e o security stamp do token e o atual.</summary>
		Task<bool> IsSessionValidAsync(ClaimsPrincipal principal);
		Task<(Result Result, string Data)> GenerateJwtTokenAsync(Guid userId);
	}
}
