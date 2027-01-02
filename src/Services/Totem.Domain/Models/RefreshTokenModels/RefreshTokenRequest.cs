namespace Totem.Domain.Models.RefreshTokenModels
{
	/// <summary>Refresh do mobile, que guarda a sessao no aparelho; o web manda os mesmos dados em cookies.</summary>
	public class RefreshTokenRequest
	{
		public Guid UserId { get; set; }
		public Guid RefreshToken { get; set; }
	}
}
