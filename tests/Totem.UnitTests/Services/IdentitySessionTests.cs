using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Moq;
using System.Security.Claims;
using Totem.Application.Services.IdentityServices;
using Totem.Common.Domain.Notification;
using Totem.Common.Extension;
using Totem.Domain.Aggregates.UserAggregate;

namespace Totem.UnitTests.Services;

public class IdentitySessionTests
{
    private const string Stamp = "STAMP-ATUAL";

    private readonly Mock<UserManager<User>> _userManager =
        new(Mock.Of<IUserStore<User>>(), null!, null!, null!, null!, null!, null!, null!, null!);

    private readonly User _user = new("Ana Souza", "ana@exemplo.com") { SecurityStamp = Stamp };

    private IdentityService Sut() =>
        new(Mock.Of<INotificator>(), _userManager.Object, null!, Options.Create(new JwtSettings()), null!, null!, null!);

    private ClaimsPrincipal Token(string? stamp)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, _user.Id.ToString()) };
        if (stamp is not null)
            claims.Add(new Claim(_userManager.Object.Options.ClaimsIdentity.SecurityStampClaimType, stamp));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    [Fact(DisplayName = "Sessão vale com usuário ativo e o stamp atual")]
    public async Task IsSessionValidAsync_WhenActiveAndSameStamp_ReturnsTrue()
    {
        _userManager.Setup(m => m.FindByIdAsync(_user.Id.ToString())).ReturnsAsync(_user);

        Assert.True(await Sut().IsSessionValidAsync(Token(Stamp)));
    }

    [Fact(DisplayName = "Stamp girado, token sem stamp, usuário inativo ou inexistente: sessão recusada")]
    public async Task IsSessionValidAsync_WhenRevoked_ReturnsFalse()
    {
        _userManager.Setup(m => m.FindByIdAsync(_user.Id.ToString())).ReturnsAsync(_user);
        Assert.False(await Sut().IsSessionValidAsync(Token("STAMP-ANTIGO")));
        Assert.False(await Sut().IsSessionValidAsync(Token(null)));

        _user.InactiveUser();
        Assert.False(await Sut().IsSessionValidAsync(Token(Stamp)));

        _userManager.Setup(m => m.FindByIdAsync(It.IsAny<string>())).ReturnsAsync((User?)null);
        Assert.False(await Sut().IsSessionValidAsync(Token(Stamp)));
    }
}
