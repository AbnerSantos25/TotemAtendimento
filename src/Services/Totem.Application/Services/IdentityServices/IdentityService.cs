using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Data;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Totem.Application.Events.Contracts;
using Totem.Application.Models;
using Totem.Common.Domain.Notification;
using Totem.Common.Enumerations;
using Totem.Common.Extension;
using Totem.Common.Localization.Resources;
using Totem.Common.Services;
using Totem.Domain.Aggregates.RefreshTokenAggregate;
using Totem.Domain.Aggregates.UserAggregate;
using Totem.Domain.Models.IdentityModels;
using Totem.SharedKernel.Models;
using Totem.SharedKernel.Services;

namespace Totem.Application.Services.IdentityServices
{
    public class IdentityService : BaseService, IIdentityService, IIdentityIntegrationService
    {
        private readonly JwtSettings _jwtSettings;
        private readonly SignInManager<User> _signInManager;
        private readonly UserManager<User> _userManager;
        private readonly RoleManager<IdentityRole<Guid>> _roleManager;
        private readonly IMediator _mediator;
        private readonly IRefreshTokenRepository _refreshTokenRepository;


        public IdentityService(INotificator notificador,
                         UserManager<User> userManager,
                         SignInManager<User> signInManager,
                         IOptions<JwtSettings> jwtSettings,
                         IMediator mediator,
                         RoleManager<IdentityRole<Guid>> roleManager,
                         IRefreshTokenRepository refreshTokenRepository) : base(notificador)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _jwtSettings = jwtSettings.Value;
            _mediator = mediator;
            _roleManager = roleManager;
            _refreshTokenRepository = refreshTokenRepository;
        }

        public async Task<(Result Result, string Data)> GenerateJwtTokenAsync(User user)
        {
            var roles = await _userManager.GetRolesAsync(user);

            var claims = new List<Claim>
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
            };

            foreach (var role in roles)
            {
                claims.Add(new Claim(ClaimTypes.Role, role));
            }

            // O stamp gira ao inativar, mudar papeis ou trocar a senha, e o IsSessionValidAsync recusa o token antigo.
            // Usuario antigo pode nao ter stamp, e o GetSecurityStampAsync lanca com stamp nulo.
            if (string.IsNullOrEmpty(user.SecurityStamp))
                await _userManager.UpdateSecurityStampAsync(user);

            claims.Add(new Claim(_userManager.Options.ClaimsIdentity.SecurityStampClaimType, await _userManager.GetSecurityStampAsync(user)));

            var key = new SymmetricSecurityKey(Encoding.ASCII.GetBytes(_jwtSettings.Secret));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: _jwtSettings.Issuer,
                audience: _jwtSettings.ValidAt,
                claims: claims,
                expires: DateTime.UtcNow.AddHours(_jwtSettings.ExpirationTime),
                signingCredentials: creds
            );

            var encodedToken = new JwtSecurityTokenHandler().WriteToken(token);

            return Successful<string>(encodedToken);
        }

		public async Task<(Result Result, List<UserSummary> data)> GetListUserAsync()
		{
			var userList = _userManager.Users.ToList();
			var userSummaries = new List<UserSummary>();

			foreach (var u in userList)
			{
				var roles = await _userManager.GetRolesAsync(u);
				userSummaries.Add(new UserSummary
				{
					Id = u.Id,
					FullName = u.FullName,
					Email = u.Email,
					IsActive = u.IsActive,
					Roles = roles.ToList()
				});
			}

			return Successful(userSummaries);
		}

        public async Task<(Result Result, AuthResult Data)> LoginUserAsync(LoginUserView loginUserView)
        {
            var contract = IdentityRequestValidation.AllowedLogin(loginUserView.Email, loginUserView.Password);
            if (!contract.IsValid)
                return Unsuccessful<AuthResult>(contract);

            var result = await _signInManager.PasswordSignInAsync(loginUserView.Email, loginUserView.Password, false, true);
            if (result.Succeeded)
            {
                var user = await _userManager.FindByEmailAsync(loginUserView.Email);
                if (user == null)
                    return Unsuccessful<AuthResult>(Errors.UserNotFound);

                if(user.IsActive is false)
                    return Unsuccessful<AuthResult>(Errors.UserInactive);

				var newRefreshToken = Guid.NewGuid();
                await _mediator.Publish(new SaveRefreshTokenEvent(newRefreshToken, user.Id));

				var jwt = await GenerateJwtTokenAsync(user);
				var roles = await _userManager.GetRolesAsync(user);
				var userView = new UserView { Id = user.Id, Email = user.Email, Name = user.FullName, IsActive = user.IsActive, Roles = roles.ToList() };

                return Successful(new AuthResult { Jwt = jwt.Data, RefreshToken = newRefreshToken, UserView = userView });
            }

            if (result.IsLockedOut)
            {
                return Unsuccessful<AuthResult>(Errors.UserTemporarilyBlocked);
            }

            return Unsuccessful<AuthResult>(Errors.IncorrectUsernamePassword);
        }

		public async Task<(Result Result, AuthResult Data)> RegisterUserAsync(RegisterUserView registerUserView)
		{
            var contract = IdentityRequestValidation.AllowedRegister(
                registerUserView.FullName, registerUserView.Email, registerUserView.Password, registerUserView.ConfirmPassword);
            if (!contract.IsValid)
                return Unsuccessful<AuthResult>(contract);

            var user = new User(registerUserView.FullName, registerUserView.Email);

            var result = await _userManager.CreateAsync(user, registerUserView.Password);

            if (result.Succeeded)
            {
                await _signInManager.SignInAsync(user, false);

                var newRefreshToken = Guid.NewGuid();
                await _mediator.Publish(new SaveRefreshTokenEvent(newRefreshToken, user.Id));

                var jwt = await GenerateJwtTokenAsync(user);

			var roles = await _userManager.GetRolesAsync(user);
				var userView = new UserView
				{
					Id = user.Id,
					Email = user.Email,
					Name = user.FullName,
					IsActive = user.IsActive,
					Roles = roles.ToList()
				};

                return Successful(new AuthResult { Jwt = jwt.Data, RefreshToken = newRefreshToken, UserView = userView });
            }

            foreach (var error in result.Errors)
            {
                Notify(error.Description);
            }
            return Unsuccessful<AuthResult>();
        }

        public async Task<Result> InactiveUser(Guid userId, ClaimsPrincipal caller)
        {
            var user = await _userManager.FindByIdAsync(userId.ToString());
            if (user == null)
                return Unsuccessful(Errors.UserNotFound);

            if (!caller.IsInRole(nameof(Role.Admin)) && await _userManager.IsInRoleAsync(user, nameof(Role.Admin)))
                return Unsuccessful(Errors.CannotModifyAdminUser);

            user.InactiveUser();

            await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);

            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                foreach (var error in updateResult.Errors)
                    Notify(error.Description);
                return Unsuccessful();
            }

            // Encerra as sessoes abertas: o JWT em uso cai na proxima requisicao e o refresh deixa de renova-lo.
            await _userManager.UpdateSecurityStampAsync(user);

            if (!await RevokeRefreshTokensAsync(userId))
                return Unsuccessful(Errors.ErrorSavingDatabase);

            return Successful();
        }

        public async Task<Result> ActiveUser(Guid userId, ClaimsPrincipal caller)
        {
            var user = await _userManager.FindByIdAsync(userId.ToString());
            if (user == null)
                return Unsuccessful(Errors.UserNotFound);

            if (!caller.IsInRole(nameof(Role.Admin)) && await _userManager.IsInRoleAsync(user, nameof(Role.Admin)))
                return Unsuccessful(Errors.CannotModifyAdminUser);

            user.ActiveUser();

            // O app nao tem tela de segundo fator: com 2FA ligado o login cai em TwoFactorRequired e o usuario
            // reativado nunca mais entra. Desligar aqui tambem conserta quem foi reativado com esse defeito.
            await _userManager.SetTwoFactorEnabledAsync(user, false);
            await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow);

            var updateResult = await _userManager.UpdateAsync(user);

            if (!updateResult.Succeeded)
            {
                foreach (var error in updateResult.Errors)
                    Notify(error.Description);
                return Unsuccessful();
            }

            return Successful();
        }

        public async Task<Result> ChangePasswordAsync(Guid userId, ChangePasswordRequest request)
        {
            var contract = IdentityRequestValidation.AllowedChangePassword(request.OldPassword, request.NewPassword, request.ConfirmNewPassword);
            if (!contract.IsValid)
                return Unsuccessful(contract);

            var user = await _userManager.FindByIdAsync(userId.ToString());

            if (user == null)
                return Unsuccessful(Errors.UserNotFound);

            if (await CheckCurrentPasswordAsync(user, request.OldPassword) is string passwordError)
                return Unsuccessful(passwordError);

            var result = await _userManager.ChangePasswordAsync(user, request.OldPassword, request.NewPassword);

            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    Notify(error.Description);

                return Unsuccessful();
            }

            // O stamp girou e o JWT em uso cai, mas o refresh renovaria a sessao: revogar tira todos os dispositivos, o invasor incluido.
            if (!await RevokeRefreshTokensAsync(userId))
                return Unsuccessful(Errors.ErrorSavingDatabase);

            return Successful();
        }

        public async Task<Result> UpdateEmailAsync(Guid userId, UpdateEmailRequest request)
        {
            var contract = IdentityRequestValidation.AllowedUpdateEmail(request.NewEmail, request.ConfirmEmail, request.Password);
            if (!contract.IsValid)
                return Unsuccessful(contract);

            var user = await _userManager.FindByIdAsync(userId.ToString());
            if (user == null)
                return Unsuccessful(Errors.UserNotFound);

            if (await CheckCurrentPasswordAsync(user, request.Password) is string passwordError)
                return Unsuccessful(passwordError);

            // O login procura pelo UserName, que nasce igual ao e-mail; o UpdateAsync barra UserName repetido.
            user.UserName = request.NewEmail;
            user.Email = request.NewEmail;

            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    Notify(error.Description);

                return Unsuccessful();
            }

            return Successful();

		}

        // Mesmo contador e bloqueio do login: sem isso, trocar senha ou e-mail vira um jeito de testar senhas sem limite.
        private async Task<string?> CheckCurrentPasswordAsync(User user, string password)
        {
            var result = await _signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
            if (result.Succeeded)
                return null;

            return result.IsLockedOut ? Errors.UserTemporarilyBlocked : Errors.IncorrectPassword;
        }

		public async Task<Result> UpdateUserRolesAsync(AssignRolesRequest request, ClaimsPrincipal caller)
		{
			var contract = IdentityRequestValidation.AllowedAssignRoles(request.Roles);
			if (!contract.IsValid)
				return Unsuccessful(contract);

			var user = await _userManager.FindByIdAsync(request.UserId.ToString());

			if (user == null)
				return Unsuccessful(Errors.UserNotFound);

			var currentRoles = await _userManager.GetRolesAsync(user);
			var requestedRoles = request.Roles.Select(r => r.ToString()).Distinct().ToList();

			// So consulta os admins quando o pedido tira o Admin do alvo.
			var targetIsLastAdmin = currentRoles.Contains(nameof(Role.Admin))
				&& !requestedRoles.Contains(nameof(Role.Admin))
				&& (await _userManager.GetUsersInRoleAsync(nameof(Role.Admin))).Count == 1;

			var rolesContract = IdentityRequestValidation.AllowedChangeRoles(
				caller.IsInRole(nameof(Role.Admin)), currentRoles.ToList(), requestedRoles, targetIsLastAdmin);
			if (!rolesContract.IsValid)
				return Unsuccessful(rolesContract);

			var rolesToAdd = requestedRoles.Except(currentRoles).ToList();
			var rolesToRemove = currentRoles.Except(requestedRoles).ToList();

			if (!rolesToAdd.Any() && !rolesToRemove.Any())
				return Successful();

			if (rolesToRemove.Any())
			{
				var removeResult = await _userManager.RemoveFromRolesAsync(user, rolesToRemove);
				if (!removeResult.Succeeded)
				{
					foreach (var error in removeResult.Errors)
						Notify(error.Description);
					return Unsuccessful();
				}
			}

			if (rolesToAdd.Any())
			{
				var addResult = await _userManager.AddToRolesAsync(user, rolesToAdd);

				if (!addResult.Succeeded)
				{
					foreach (var error in addResult.Errors)
						Notify(error.Description);
					return Unsuccessful();
				}
			}

			// O JWT leva os papeis: girar o stamp faz o papel tirado deixar de valer na proxima requisicao do alvo.
			await _userManager.UpdateSecurityStampAsync(user);

			return Successful();
		}

		
		public async Task<(Result Result, string Data)> GenerateJwtTokenAsync(Guid userId)
		{
			var user = await _userManager.FindByIdAsync(userId.ToString());
			if (user == null)
				return Unsuccessful<string>(Errors.UserNotFound);

            var tokenResult = await GenerateJwtTokenAsync(user);
            if (!tokenResult.Result.Success)
                return Unsuccessful<string>();

            return Successful(tokenResult.Data);
        }

        public async Task<bool> IsActiveUserAsync(Guid userId)
        {
            var user = await _userManager.FindByIdAsync(userId.ToString());
            return user is { IsActive: true };
        }

        // ponytail: 1 busca por PK a cada requisicao autenticada; se pesar, IMemoryCache com TTL curto e descarte ao girar o stamp.
        public async Task<bool> IsSessionValidAsync(ClaimsPrincipal principal)
        {
            if (principal.GetUserId() is not Guid userId)
                return false;

            var tokenStamp = principal.FindFirstValue(_userManager.Options.ClaimsIdentity.SecurityStampClaimType);
            var user = await _userManager.FindByIdAsync(userId.ToString());

            return user is { IsActive: true } && tokenStamp is not null && user.SecurityStamp == tokenStamp;
        }
                
        public async Task<Result> LogoutAsync(Guid userId)
        {
            var user = await _userManager.FindByIdAsync(userId.ToString());
            if (user == null) return Unsuccessful(Errors.UserNotFound);

            await _signInManager.SignOutAsync();

            if (!await RevokeRefreshTokensAsync(userId))
                return Unsuccessful(Errors.ErrorSavingDatabase);

            return Successful();
        }

        // Revoga so os tokens ainda validos e pula o commit sem nenhum: o CommitAsync trata 0 linhas como falha.
        private async Task<bool> RevokeRefreshTokensAsync(Guid userId)
        {
            var activeTokens = (await _refreshTokenRepository.GetByUserIdAsync(userId)).Where(t => !t.Revoked).ToList();
            if (activeTokens.Count == 0)
                return true;

            foreach (var token in activeTokens)
            {
                token.Revoke();
                _refreshTokenRepository.Update(token);
            }

            return await _refreshTokenRepository.UnitOfWork.CommitAsync();
        }

        public async Task<(Result Result, UserView Data)> GetMeAsync(Guid userId)
        {
            var user = await _userManager.FindByIdAsync(userId.ToString());
            if (user == null)
                return Unsuccessful<UserView>(Errors.UserNotFound);

            var roles = await _userManager.GetRolesAsync(user);
            var userView = new UserView
            {
                Id = user.Id,
                Email = user.Email,
                Name = user.FullName,
                IsActive = user.IsActive,
                Roles = roles.ToList()
            };

            return Successful(userView);
        }

    }
}