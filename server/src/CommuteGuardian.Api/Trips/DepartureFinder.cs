using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Go;

namespace CommuteGuardian.Api.Trips;

/// <summary>Finds what people can catch at the start of a commute, whichever agency runs it.</summary>
public sealed class DepartureFinder(LiveTripFeed ttc, GoTrains go)
{
    /// <summary>Returns those due at the first stop, soonest first, or none if live times aren't available.</summary>
    public async Task<List<LiveDeparture>> GetAsync(Commute commute, DateOnly date, CancellationToken cancellationToken)
    {
        var first = commute.Lines[0];
        if (LineCatalog.GetFeedRoute(first.LineId)?.Agency != Agencies.Go)
        {
            return await ttc.GetDeparturesAsync(first, cancellationToken);
        }

        return (await go.GetTrainsAsync(commute, first, date, cancellationToken) ?? [])
            .Where(train => !train.IsCancelled)
            .Select(train => new LiveDeparture(train.Number, train.BoardAt, train.AlightAt, train.BeThereAt))
            .ToList();
    }
}
