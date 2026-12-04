using Microsoft.AspNetCore.Authentication;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using oed_authz.Settings;
using oed_authz.Utils;

namespace oed_authz.Authorization;

public static class AuthenticationServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Bearer authentication against the two well-known endpoints in <see cref="GeneralSettings"/>. A policy scheme
        /// forwards each request to the JwtBearer scheme whose metadata host matches the token's issuer host, and to
        /// <see cref="RejectedIssuerAuthenticationHandler"/> when neither matches.
        /// </summary>
        public IServiceCollection AddOedAuthzAuthentication(IConfiguration configuration)
        {
            var generalSettings = configuration.GetSection(Constants.ConfigurationSectionGeneralSettings);
            var maskinportenMetadataAddress = generalSettings[nameof(GeneralSettings.MaskinportenOauth2WellKnownEndpoint)]!;
            var maskinportenAuxillaryMetadataAddress =
                generalSettings[nameof(GeneralSettings.MaskinportenAuxillaryOauth2WellKnownEndpoint)]!;
            var maskinportenIssuerHost = new Uri(maskinportenMetadataAddress).Host;
            var maskinportenAuxillaryIssuerHost = new Uri(maskinportenAuxillaryMetadataAddress).Host;

            services.AddAuthentication(options =>
                {
                    options.DefaultScheme = Constants.MaskinportenOrAltinnAuthentication;
                    options.DefaultChallengeScheme = Constants.MaskinportenOrAltinnAuthentication;
                })
                // Add support for the Oauth2 with Maskinporten as issuer
                .AddJwtBearer(Constants.MaskinportenAuthentication, options =>
                {
                    options.MetadataAddress = maskinportenMetadataAddress;
                    options.TokenValidationParameters = CreateTokenValidationParameters();
                })
                // Add support for Oauth2 with Maskinporten as issuer (auxillary). Used to support "ver" as well as "test"
                // in non-production environments
                .AddJwtBearer(Constants.MaskinportenAuxillaryAuthentication, options =>
                {
                    options.MetadataAddress = maskinportenAuxillaryMetadataAddress;
                    options.TokenValidationParameters = CreateTokenValidationParameters();
                })
                .AddPolicyScheme(Constants.MaskinportenOrAltinnAuthentication, Constants.MaskinportenOrAltinnAuthentication, options =>
                {
                    options.ForwardDefaultSelector = context =>
                    {
                        string? issuer = null;

                        // Tokens from unknown issuers are rejected instead of falling back to one of the JwtBearer schemes
                        var scheme = Constants.RejectedIssuerAuthentication;

                        var authHeader = context.Request.Headers[HeaderNames.Authorization].ToString();
                        if (!string.IsNullOrEmpty(authHeader) && authHeader.StartsWith("Bearer "))
                        {
                            var token = authHeader["Bearer ".Length..].Trim();
                            issuer = JwtReader.GetIssuerFromJwt(token);

                            if (Uri.TryCreate(issuer, UriKind.Absolute, out var issuerUri))
                            {
                                if (string.Equals(issuerUri.Host, maskinportenAuxillaryIssuerHost, StringComparison.OrdinalIgnoreCase))
                                {
                                    scheme = Constants.MaskinportenAuxillaryAuthentication;
                                }
                                else if (string.Equals(issuerUri.Host, maskinportenIssuerHost, StringComparison.OrdinalIgnoreCase))
                                {
                                    scheme = Constants.MaskinportenAuthentication;
                                }
                            }
                        }

                        // Records which issuers real callers use, so issuer enforcement can be verified per environment.
                        // Accepted issuers log at Debug, below the deployed minimum; rejected ones at Warning.
                        if (!string.IsNullOrEmpty(authHeader))
                        {
                            var logger = context.RequestServices.GetRequiredService<ILoggerFactory>()
                                .CreateLogger("oed_authz.Authentication.IssuerSelector");
                            logger.Log(
                                scheme == Constants.RejectedIssuerAuthentication ? LogLevel.Warning : LogLevel.Debug,
                                "Bearer token with issuer {TokenIssuer} on {Path} forwarded to authentication scheme {AuthenticationScheme}",
                                issuer ?? "(unreadable)", context.Request.Path.Value, scheme);
                        }

                        return scheme;
                    };
                })
                .AddScheme<AuthenticationSchemeOptions, RejectedIssuerAuthenticationHandler>(
                    Constants.RejectedIssuerAuthentication, _ => { });

            return services;
        }
    }

    private static TokenValidationParameters CreateTokenValidationParameters() => new()
    {
        ValidateIssuerSigningKey = true,
        // No ValidIssuer: the handler validates against the issuer in the well-known metadata
        ValidateIssuer = true,
        ValidateAudience = false,
        RequireExpirationTime = true,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero
    };
}
