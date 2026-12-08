using System.Security.Claims;
using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using oed_authz.Authorization;
using oed_authz.Settings;

namespace oed_authz.UnitTests.Authorization;

// Runs the schemes exactly as AddOedAuthzAuthentication registers them, configured as in tt02, with only the
// metadata documents swapped for static ones (GHSA-gmhw-2mcr-phvg).
public class AuthenticationServiceCollectionExtensionsTests : IDisposable
{
    private const string _altinnIssuer = "https://platform.tt02.altinn.no/authentication/api/v1/openid/";
    private const string _maskinportenIssuer = "https://test.maskinporten.no/";

    private readonly RsaSecurityKey _altinnKey = new(RSA.Create(2048)) { KeyId = "altinn" };
    private readonly RsaSecurityKey _maskinportenKey = new(RSA.Create(2048)) { KeyId = "maskinporten" };
    private readonly ServiceProvider _services;

    public AuthenticationServiceCollectionExtensionsTests()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{Constants.ConfigurationSectionGeneralSettings}:{nameof(GeneralSettings.MaskinportenOauth2WellKnownEndpoint)}"] =
                    "https://platform.tt02.altinn.no/authentication/api/v1/openid/.well-known/openid-configuration/",
                [$"{Constants.ConfigurationSectionGeneralSettings}:{nameof(GeneralSettings.MaskinportenAuxillaryOauth2WellKnownEndpoint)}"] =
                    "https://test.maskinporten.no/.well-known/oauth-authorization-server/",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOedAuthzAuthentication(configuration);
        UseStaticMetadata(services, Constants.MaskinportenAuthentication, _altinnIssuer, _altinnKey);
        UseStaticMetadata(services, Constants.MaskinportenAuxillaryAuthentication, _maskinportenIssuer, _maskinportenKey);

        _services = services.BuildServiceProvider();
    }

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task AcceptsAMaskinportenToken()
    {
        var result = await Authenticate(CreateToken(_maskinportenIssuer, _maskinportenKey));

        result.Succeeded.Should().BeTrue(result.Failure?.Message);
        result.Ticket!.AuthenticationScheme.Should().Be(Constants.MaskinportenAuxillaryAuthentication);
    }

    [Fact]
    public async Task AcceptsAnAltinnToken()
    {
        var result = await Authenticate(CreateToken(_altinnIssuer, _altinnKey));

        result.Succeeded.Should().BeTrue(result.Failure?.Message);
        result.Ticket!.AuthenticationScheme.Should().Be(Constants.MaskinportenAuthentication);
    }

    [Fact]
    public async Task RejectsATokenWhoseIssuerDiffersFromTheMetadataIssuerOnTheSameHost()
    {
        var result = await Authenticate(CreateToken("https://test.maskinporten.no/other/", _maskinportenKey));

        result.Succeeded.Should().BeFalse();
        result.Failure.Should().BeOfType<SecurityTokenInvalidIssuerException>();
    }

    [Fact]
    public async Task RejectsATokenFromAnUnknownIssuerInsteadOfFallingBack()
    {
        // Signed with Maskinporten's key: the old fallback to the auxiliary (Maskinporten) scheme accepted this.
        var result = await Authenticate(CreateToken("https://unknown.example/", _maskinportenKey));

        result.Succeeded.Should().BeFalse();
        result.Failure!.Message.Should().Be("The bearer token is not from an accepted issuer.");
    }

    [Theory]
    [InlineData("Bearer not-a-jwt")]
    [InlineData("Bearer a.!!!.c")]
    [InlineData("Basic dXNlcjpwYXNz")]
    public async Task RejectsAnUnreadableOrNonBearerAuthorizationHeader(string authorization)
    {
        var result = await Authenticate(authorization: authorization);

        result.Succeeded.Should().BeFalse();
        result.Failure.Should().NotBeNull();
    }

    [Fact]
    public async Task GivesNoResultWithoutAnAuthorizationHeader()
    {
        var result = await Authenticate(authorization: null);

        result.None.Should().BeTrue();
    }

    private async Task<AuthenticateResult> Authenticate(string? token = null, string? authorization = "")
    {
        using var scope = _services.CreateScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var header = token is not null ? $"Bearer {token}" : authorization;
        if (!string.IsNullOrEmpty(header))
        {
            context.Request.Headers.Authorization = header;
        }

        return await context.AuthenticateAsync();
    }

    private static string CreateToken(string issuer, SecurityKey key) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Subject = new ClaimsIdentity([new Claim("scope", Constants.ScopeExternal)]),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256),
        });

    private static void UseStaticMetadata(IServiceCollection services, string scheme, string issuer, SecurityKey key)
    {
        var metadata = new OpenIdConnectConfiguration { Issuer = issuer };
        metadata.SigningKeys.Add(key);

        services.PostConfigure<JwtBearerOptions>(scheme, options =>
            options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(metadata));
    }
}
