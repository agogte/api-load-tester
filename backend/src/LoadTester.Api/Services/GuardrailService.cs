using System.Net;
using System.Net.Sockets;
using LoadTester.Api.Infrastructure;
using LoadTester.Api.Models;
using Microsoft.Extensions.Options;

namespace LoadTester.Api.Services;

public interface IGuardrailService
{
    /// <summary>Checks the load profile against the configured limits.</summary>
    void ValidateLoadProfile(LoadProfile load);

    /// <summary>
    /// Requires the external-target acknowledgement for anything that isn't localhost,
    /// a private network address, or in the configured allowlist.
    /// </summary>
    Task ValidateTargetAsync(Uri target, bool acknowledged, CancellationToken ct);
}

public sealed class GuardrailService(IOptions<LoadTesterOptions> options) : IGuardrailService
{
    private readonly LoadTesterOptions _options = options.Value;

    public void ValidateLoadProfile(LoadProfile load)
    {
        var errors = new Dictionary<string, string[]>();
        void Check(bool ok, string field, string message)
        {
            if (!ok) errors[field] = [message];
        }

        Check(load.RatePerSecond is >= 1 && load.RatePerSecond <= _options.MaxRatePerSecond,
            "load.ratePerSecond", $"Rate must be between 1 and {_options.MaxRatePerSecond} req/s.");
        Check(load.DurationSeconds is >= 1 && load.DurationSeconds <= _options.MaxDurationSeconds,
            "load.durationSeconds", $"Duration must be between 1 and {_options.MaxDurationSeconds} seconds.");
        Check(load.RampUpSeconds >= 0 && load.RampUpSeconds <= load.DurationSeconds,
            "load.rampUpSeconds", "Ramp-up must be between 0 and the duration.");
        Check(load.MaxConcurrency is >= 1 && load.MaxConcurrency <= _options.MaxConcurrency,
            "load.maxConcurrency", $"Max concurrency must be between 1 and {_options.MaxConcurrency}.");
        Check(load.TimeoutSeconds is >= 1 && load.TimeoutSeconds <= _options.MaxTimeoutSeconds,
            "load.timeoutSeconds", $"Timeout must be between 1 and {_options.MaxTimeoutSeconds} seconds.");
        Check(load.MaxConnectionsPerServer >= 0,
            "load.maxConnectionsPerServer", "Max connections per server can't be negative (0 = no limit).");

        if (errors.Count > 0)
            throw new RequestValidationException(errors);
    }

    public async Task ValidateTargetAsync(Uri target, bool acknowledged, CancellationToken ct)
    {
        if (acknowledged || await IsTrustedAsync(target.IdnHost, ct))
            return;

        throw new RequestValidationException("acknowledgeExternalTarget",
            $"'{target.Host}' is not a local or private address. Set acknowledgeExternalTarget to true " +
            "to confirm you own this host or are authorized to load test it.");
    }

    private async Task<bool> IsTrustedAsync(string host, CancellationToken ct)
    {
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ||
            _options.AllowedTargetHosts.Any(h => h.Equals(host, StringComparison.OrdinalIgnoreCase)))
            return true;

        if (IPAddress.TryParse(host.Trim('[', ']'), out var literal))
            return IsPrivate(literal);

        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, ct);
            return addresses.Length > 0 && addresses.All(IsPrivate);
        }
        catch (SocketException)
        {
            // Unresolvable: let the run report HostNotFound rather than blocking here.
            return true;
        }
    }

    internal static bool IsPrivate(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip)) return true;

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            return b[0] == 10
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 169 && b[1] == 254);
        }

        return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal;
    }
}
