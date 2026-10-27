using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Moq;
using Totem.Application.Services.IdentityServices;
using Totem.Common.Data;
using Totem.Common.Domain.Notification;
using Totem.Common.Extension;
using Totem.Common.Localization.Resources;
using Totem.Domain.Aggregates.RefreshTokenAggregate;
using Totem.Domain.Aggregates.UserAggregate;
using Totem.Domain.Models.IdentityModels;
using SignInResult = Microsoft.AspNetCore.Identity.SignInResult;

namespace Totem.UnitTests.Services;

/// <summary>A senha atual da troca de senha e da troca de e-mail conta para o mesmo bloqueio do login.</summary>
public class IdentityPasswordTests
{
    private readonly Mock<UserManager<User>> _userManager =
        new(Mock.Of<IUserStore<User>>(), null!, null!, null!, null!, null!, null!, null!, null!);

    private readonly Mock<SignInManager<User>> _signInManager;

    private readonly Mock<IRefreshTokenRepository> _refreshTokens = new();

    private readonly User _user = new("Ana Souza", "ana@exemplo.com");

    private readonly ChangePasswordRequest _changePassword = new() { OldPassword = "Errada@1", NewPassword = "Nova@123", ConfirmNewPassword = "Nova@123" };

    public IdentityPasswordTests()
    {
        _signInManager = new(_userManager.Object, Mock.Of<IHttpContextAccessor>(), Mock.Of<IUserClaimsPrincipalFactory<User>>(), null!, null!, null!, null!);
        _userManager.Setup(m => m.FindByIdAsync(_user.Id.ToString())).ReturnsAsync(_user);
    }

    private IdentityService Sut() =>
        new(Mock.Of<INotificator>(), _userManager.Object, _signInManager.Object, Options.Create(new JwtSettings()), null!, null!, _refreshTokens.Object);

    private void CurrentPasswordCheck(string password, SignInResult result) =>
        _signInManager.Setup(m => m.CheckPasswordSignInAsync(_user, password, true)).ReturnsAsync(result);

    [Fact(DisplayName = "Senha atual errada conta tentativa e não troca a senha")]
    public async Task ChangePassword_WhenCurrentPasswordWrong_CountsAttemptAndKeepsPassword()
    {
        CurrentPasswordCheck(_changePassword.OldPassword, SignInResult.Failed);

        var result = await Sut().ChangePasswordAsync(_user.Id, _changePassword);

        Assert.Equal(new[] { Errors.IncorrectPassword }, result.GetNotifications().Select(n => n.Message));
        _signInManager.Verify(m => m.CheckPasswordSignInAsync(_user, _changePassword.OldPassword, true), Times.Once);
        _userManager.Verify(m => m.ChangePasswordAsync(It.IsAny<User>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact(DisplayName = "Conta bloqueada por tentativas não troca a senha")]
    public async Task ChangePassword_WhenLockedOut_ReturnsBlocked()
    {
        CurrentPasswordCheck(_changePassword.OldPassword, SignInResult.LockedOut);

        var result = await Sut().ChangePasswordAsync(_user.Id, _changePassword);

        Assert.Equal(new[] { Errors.UserTemporarilyBlocked }, result.GetNotifications().Select(n => n.Message));
        _userManager.Verify(m => m.ChangePasswordAsync(It.IsAny<User>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact(DisplayName = "Troca de senha revoga os refresh tokens: todos os dispositivos caem, o invasor incluído")]
    public async Task ChangePassword_WhenSucceeded_RevokesRefreshTokens()
    {
        var activeToken = new RefreshToken(Guid.NewGuid(), _user.Id, DateTime.UtcNow.AddHours(8), false);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.CommitAsync()).ReturnsAsync(true);
        _refreshTokens.Setup(r => r.GetByUserIdAsync(_user.Id)).ReturnsAsync([activeToken]);
        _refreshTokens.Setup(r => r.UnitOfWork).Returns(unitOfWork.Object);
        CurrentPasswordCheck(_changePassword.OldPassword, SignInResult.Success);
        _userManager.Setup(m => m.ChangePasswordAsync(_user, _changePassword.OldPassword, _changePassword.NewPassword)).ReturnsAsync(IdentityResult.Success);

        var result = await Sut().ChangePasswordAsync(_user.Id, _changePassword);

        Assert.True(result.Success);
        Assert.True(activeToken.Revoked);
        unitOfWork.Verify(u => u.CommitAsync(), Times.Once);
    }

    private LoginUserView Login(string password) => new() { Email = _user.Email!, Password = password };

    private void VerifyNoIdentityCookie()
    {
        _signInManager.Verify(m => m.PasswordSignInAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never);
        _signInManager.Verify(m => m.SignInAsync(It.IsAny<User>(), It.IsAny<bool>(), It.IsAny<string>()), Times.Never);
    }

    [Fact(DisplayName = "Login com senha errada conta tentativa e não grava o cookie do Identity")]
    public async Task Login_WhenPasswordWrong_CountsAttemptWithoutIdentityCookie()
    {
        _userManager.Setup(m => m.FindByNameAsync(_user.Email!)).ReturnsAsync(_user);
        CurrentPasswordCheck("Errada@1", SignInResult.Failed);

        var result = await Sut().LoginUserAsync(Login("Errada@1"));

        Assert.Equal(new[] { Errors.IncorrectUsernamePassword }, result.Result.GetNotifications().Select(n => n.Message));
        _signInManager.Verify(m => m.CheckPasswordSignInAsync(_user, "Errada@1", true), Times.Once);
        VerifyNoIdentityCookie();
    }

    [Fact(DisplayName = "Login de conta bloqueada por tentativas é recusado")]
    public async Task Login_WhenLockedOut_ReturnsBlocked()
    {
        _userManager.Setup(m => m.FindByNameAsync(_user.Email!)).ReturnsAsync(_user);
        CurrentPasswordCheck("Senha@1", SignInResult.LockedOut);

        var result = await Sut().LoginUserAsync(Login("Senha@1"));

        Assert.Equal(new[] { Errors.UserTemporarilyBlocked }, result.Result.GetNotifications().Select(n => n.Message));
        VerifyNoIdentityCookie();
    }

    [Fact(DisplayName = "Login com e-mail inexistente responde como senha errada, sem revelar se a conta existe")]
    public async Task Login_WhenUserUnknown_ReturnsIncorrectCredentials()
    {
        _userManager.Setup(m => m.FindByNameAsync(It.IsAny<string>())).ReturnsAsync((User?)null);

        var result = await Sut().LoginUserAsync(Login("Senha@1"));

        Assert.Equal(new[] { Errors.IncorrectUsernamePassword }, result.Result.GetNotifications().Select(n => n.Message));
        _signInManager.Verify(m => m.CheckPasswordSignInAsync(It.IsAny<User>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
    }

    [Fact(DisplayName = "Conta bloqueada por tentativas não troca o e-mail")]
    public async Task UpdateEmail_WhenLockedOut_ReturnsBlocked()
    {
        CurrentPasswordCheck("Senha@1", SignInResult.LockedOut);

        var result = await Sut().UpdateEmailAsync(_user.Id, new UpdateEmailRequest { NewEmail = "novo@exemplo.com", ConfirmEmail = "novo@exemplo.com", Password = "Senha@1" });

        Assert.Equal(new[] { Errors.UserTemporarilyBlocked }, result.GetNotifications().Select(n => n.Message));
        _userManager.Verify(m => m.UpdateAsync(It.IsAny<User>()), Times.Never);
    }
}
