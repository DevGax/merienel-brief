using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Infrastructure.Identity;

namespace MerienelBrief.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Segundo factor en las pruebas: TOTP propio (RFC 6238, HMAC-SHA1, 30 s, 6 dígitos), independiente del de
/// Identity, para comprobar que lo que se muestra al usuario funciona con cualquier app de autenticación.
/// </summary>
public static class MfaHelpers
{
    /// <summary>Código para el instante dado (por defecto, el actual, desplazado <paramref name="stepOffset"/> pasos).</summary>
    public static string Totp(string sharedKey, int stepOffset = 0, DateTimeOffset? at = null)
    {
        ArgumentNullException.ThrowIfNull(sharedKey);
        var step = ((at ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds() / 30) + stepOffset;
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);
        // RFC 6238 y las apps de autenticación usan HMAC-SHA1; aquí no protege nada, reproduce el estándar.
#pragma warning disable CA5350
        var hash = HMACSHA1.HashData(Base32(sharedKey), counter);
#pragma warning restore CA5350
        var offset = hash[^1] & 0x0F;
        var binary = (BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(offset, 4)) & 0x7FFFFFFF) % 1_000_000;
        return binary.ToString("D6", CultureInfo.InvariantCulture);
    }

    /// <summary>Configura y activa el segundo factor de la sesión del cliente (cookie incluida) y refresca el token.</summary>
    public static async Task<(string SharedKey, IReadOnlyList<string> RecoveryCodes, SessionResponse Session)> EnrollMfaAsync(this HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        var setupResponse = await client.PostEmptyAsync("/api/v1/auth/mfa/setup");
        Assert.Equal(HttpStatusCode.OK, setupResponse.StatusCode);
        var setup = (await setupResponse.Content.ReadFromJsonAsync<MfaSetup>(AuthHelpers.Ct))!;
        Assert.StartsWith("otpauth://totp/", setup.AuthenticatorUri, StringComparison.Ordinal);

        var enabled = await client.PostJsonAsync("/api/v1/auth/mfa/enable", new MfaCodeRequest(Totp(setup.SharedKey)), csrf: true);
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        var codes = (await enabled.Content.ReadFromJsonAsync<RecoveryCodesResponse>(AuthHelpers.Ct))!.RecoveryCodes;

        var refreshed = await client.PostEmptyAsync("/api/v1/auth/refresh");
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var session = (await refreshed.Content.ReadFromJsonAsync<SessionResponse>(AuthHelpers.Ct))!;
        Assert.True(session.Mfa);
        client.DefaultRequestHeaders.Authorization = new("Bearer", session.AccessToken);
        return (setup.SharedKey, codes, session);
    }

    /// <summary>Acceso en dos pasos: contraseña (reto) y código.</summary>
    public static async Task<HttpResponseMessage> LoginWithMfaAsync(this HttpClient client, string email, string code, string password = AuthHelpers.StrongPassword)
    {
        var challenge = await client.PasswordStepAsync(email, password);
        return await client.PostJsonAsync("/api/v1/auth/login/mfa", new MfaLoginRequest(challenge.Challenge, code));
    }

    public static async Task<MfaChallengeResponse> PasswordStepAsync(this HttpClient client, string email, string password = AuthHelpers.StrongPassword)
    {
        var response = await client.PostJsonAsync("/api/v1/auth/login", new LoginRequest(email, password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var challenge = (await response.Content.ReadFromJsonAsync<MfaChallengeResponse>(AuthHelpers.Ct))!;
        Assert.True(challenge.MfaRequired);
        return challenge;
    }

    private static byte[] Base32(string value)
    {
        const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var clean = value.Replace(" ", string.Empty, StringComparison.Ordinal).TrimEnd('=').ToUpperInvariant();
        var output = new List<byte>(clean.Length * 5 / 8);
        int buffer = 0, bits = 0;
        foreach (var c in clean)
        {
            buffer = (buffer << 5) | Alphabet.IndexOf(c, StringComparison.Ordinal);
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                output.Add((byte)((buffer >> bits) & 0xFF));
            }
        }

        return [.. output];
    }
}
