namespace oed_authz.Settings;

public class GeneralSettings
{
    /// <summary>
    /// Well-known endpoint of the issuer behind the MaskinportenAuxillary scheme. Deployed environments set it to
    /// Maskinporten (maskinporten.no / test.maskinporten.no); the local default is the TT02 Altinn platform.
    /// </summary>
    public string MaskinportenAuxillaryOauth2WellKnownEndpoint { get; set; } = null!;

    /// <summary>
    /// Well-known endpoint of the issuer behind the Maskinporten scheme. Deployed environments set it to the Altinn
    /// platform (platform.altinn.no / platform.tt02.altinn.no); the local default is test.maskinporten.no.
    /// </summary>
    public string MaskinportenOauth2WellKnownEndpoint { get; set; } = null!;
    public string OedEventAuthQueryParameter { get; set; } = null!;
}
