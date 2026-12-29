using Microsoft.Extensions.Options;

namespace CommuteGuardian.Api.Alerts;

public sealed class TtcFeedClient(HttpClient http, IOptions<TtcFeedOptions> options)
{
    public async Task<IReadOnlyList<TransitAlert>> GetAlertsAsync(CancellationToken cancellationToken) =>
        AlertFeedParser.Parse(await http.GetByteArrayAsync(options.Value.AlertsUrl, cancellationToken));
}
