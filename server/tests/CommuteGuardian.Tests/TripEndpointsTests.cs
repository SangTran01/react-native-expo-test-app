using System.Net;
using System.Net.Http.Json;
using System.Text;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Trips;

namespace CommuteGuardian.Tests;

public sealed class TripEndpointsTests : IDisposable
{
    private static readonly RouteSearchRequest Trip = new(new(43.65304, -79.39801), new(43.6540, -79.4667), "07:45");

    private readonly ApiFactory _factory = new();
    private readonly HttpClient _phone;

    public TripEndpointsTests() => _phone = _factory.CreateDevice(new string('a', 43));

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Needs_a_device_secret()
    {
        var response = await _factory.CreateDevice(null).PostAsJsonAsync("/api/routes/search", Trip);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Lists_nearby_places_once_each()
    {
        const string areas = """[{"name":"Toronto","adminLevel":6,"default":true},{"name":"Annex","adminLevel":10}]""";
        _factory.Transitous = _ => Json($$"""
            [
              {"type":"STOP","name":"Spadina Station","lat":43.667,"lon":-79.404,"areas":{{areas}}},
              {"type":"STOP","name":"Spadina Station","lat":43.668,"lon":-79.404,"areas":{{areas}}},
              {"type":"STOP","name":"Spadina Station - Westbound Platform","lat":43.667,"lon":-79.405,"areas":{{areas}}},
              {"type":"PLACE","name":"Spadina","lat":53.5,"lon":-113.5,"areas":[]}
            ]
            """);

        var response = await _phone.PostAsJsonAsync("/api/places/search", new PlaceSearchRequest(" spadina station "));

        Assert.Equal(
            [new Place("Spadina Station", "Annex, Toronto", 43.667, -79.404)],
            await response.Content.ReadFromJsonAsync<List<Place>>());
    }

    [Theory]
    [InlineData("100 Queen St W", "100 Queen Street West")]
    [InlineData("100 queen st. w., Toronto, ON M5H 2N2, Canada", "100 queen Street West, Toronto")]
    [InlineData("5040 Yonge St, North York, Ontario", "5040 Yonge Street, North York")]
    [InlineData("55 St Clair Ave E Toronto ON M4T1M2", "55 St Clair Avenue East Toronto")]
    [InlineData("100 Main St, London", "100 Main Street, London")]
    [InlineData("St Clair West Station", "St Clair West Station")]
    [InlineData("Union Station, Toronto", "Union Station, Toronto")]
    public async Task Writes_out_addresses_for_the_search(string typed, string expected)
    {
        var searched = "";
        _factory.Transitous = request =>
        {
            searched = Uri.UnescapeDataString(request.RequestUri!.Query.Split("text=")[1].Split('&')[0]);
            return Json("[]");
        };

        await _phone.PostAsJsonAsync("/api/places/search", new PlaceSearchRequest(typed));

        Assert.Equal(expected, searched);
    }

    [Fact]
    public async Task Lists_the_exact_address_first()
    {
        static string Match(string name, string city) =>
            $$"""{"type":"ADDRESS","name":"{{name}}","lat":43.6,"lon":-79.5,"areas":[{"name":"{{city}}","adminLevel":6,"default":true}]}""";
        _factory.Transitous = _ => Json($"[{string.Join(',',
            Match("10 Queen Street West", "Toronto"),
            Match("100 Queen Street West Unit 2", "Toronto"),
            Match("100 Queen Street West", "Oakville"),
            Match("100 Queen St W", "Toronto"),
            Match("100 Queen Street West", "Toronto"))}]");

        var response = await _phone.PostAsJsonAsync("/api/places/search", new PlaceSearchRequest("100 queen st w, toronto"));

        Assert.Equal(
            [
                ("100 Queen St W", "Toronto"),
                ("100 Queen Street West", "Oakville"),
                ("100 Queen Street West Unit 2", "Toronto"),
                ("10 Queen Street West", "Toronto"),
            ],
            (await response.Content.ReadFromJsonAsync<List<Place>>())!.Select(place => (place.Name, place.Detail)));
    }

    [Fact]
    public async Task Turns_a_trip_into_lines_directions_and_stops()
    {
        var option = Assert.Single(await PlanAsync(Itinerary(44, Walk(1), Streetcar510, Walk(6), Line2)));

        Assert.Equal((44, 7), (option.Minutes, option.WalkMinutes));
        Assert.Equal(
            [
                ("ttc-510", "510 Spadina", "northbound", "Spadina Ave at Dundas St West", "Spadina Station"),
                ("ttc-2", "Line 2", "westbound", "Spadina Station", "High Park Station"),
            ],
            option.Lines.Select(line => (line.Id, line.Name, line.Direction, line.From, line.To)));
        Assert.Equal(["7349", "7350", "14816"], option.Lines[0].StopIds!);
        Assert.Equal(["Spadina Ave at Nassau St"], option.Lines[0].Via!);
    }

    [Fact]
    public async Task Watches_both_directions_when_a_line_turns_back_on_itself()
    {
        var line1 = Leg("SUBWAY", "ca-on-TTC_1", "1", "Line 1 (Yonge-University)", "TTC", "Line 1 towards Vaughan",
            ("King Station - Southbound Platform", "13814"), ("St Patrick Station - Northbound Platform", "13822"));

        Assert.Null(Assert.Single(await PlanAsync(Itinerary(20, line1))).Lines[0].Direction);
    }

    [Fact]
    public async Task Names_lines_that_people_cannot_choose_by_hand()
    {
        var option = Assert.Single(await PlanAsync(Itinerary(
            60,
            Leg("BUS", "ca-on-TTC_929", "929", "Dufferin Express", "TTC", "North - 929 Dufferin Express", ("A", "ca-on-TTC_1"), ("B", "ca-on-TTC_2")),
            Leg("REGIONAL_RAIL", "ca-on-Metrolinx-gotransit_01270427-GT", "KI", "Kitchener", "GO Transit", "", ("B", "ca-on-Metrolinx-gotransit_BE"), ("C", "ca-on-Metrolinx-gotransit_UN")),
            Leg("BUS", "ca-on-MiWay_126", "126", "Burnhamthorpe", "MiWay", "126 W", ("C", "ca-on-MiWay_1"), ("D", "ca-on-MiWay_2")))));

        Assert.Equal(
            [
                ("ttc-929", "929 Dufferin Express", "northbound", 2),
                ("go-kitchener", "Kitchener GO", null, 2),
                ("other-miway-126", "MiWay 126", null, 0),
            ],
            option.Lines.Select(line => (line.Id, line.Name, line.Direction, line.StopIds!.Count)));
    }

    [Fact]
    public async Task Remembers_which_go_train_a_trip_was_planned_with()
    {
        var start = DateTimeOffset.Parse("2027-01-06T17:00:30-05:00");
        _factory.Transitous = _ => Plan(start, _ => new
        {
            duration = 60 * 60,
            startTime = start,
            legs = new[]
            {
                new
                {
                    mode = "SUBWAY", duration = 15 * 60, startTime = start.AddMinutes(4), routeId = "ca-on-TTC_1", agencyName = "TTC",
                    from = new { name = "St Patrick Station", stopId = "ca-on-TTC_1" }, to = new { name = "Union Station", stopId = "ca-on-TTC_2" },
                },
                new
                {
                    mode = "REGIONAL_RAIL", duration = 28 * 60, startTime = DateTimeOffset.Parse("2027-01-06T17:35:00-05:00"),
                    routeId = "ca-on-Metrolinx-gotransit_1-LW", agencyName = "GO Transit",
                    from = new { name = "Union Station GO", stopId = "ca-on-Metrolinx-gotransit_UN" },
                    to = new { name = "Port Credit GO", stopId = "ca-on-Metrolinx-gotransit_PO" },
                },
            },
        });

        var response = await _phone.PostAsJsonAsync("/api/routes/search", Trip with { LeaveAt = "17:00" });

        var option = (await response.Content.ReadFromJsonAsync<List<RouteOption>>())![0];
        Assert.Null(option.Lines[0].Ride);
        Assert.Equal(["UN", "PO"], option.Lines[1].StopIds!);
        Assert.Equal(new PlannedRideDto(BoardAfterMinutes: 35, WaitMinutes: 15, RideMinutes: 28), option.Lines[1].Ride);
    }

    [Fact]
    public async Task Prefers_fewer_transfers_and_lists_each_combination_once()
    {
        var bus = Leg("BUS", "ca-on-TTC_63", "63", "Ossington", "TTC", "North - 63 Ossington", ("A", "1"), ("B", "2"));

        var options = await PlanAsync(
            Itinerary(41, Streetcar510, bus, Line2),
            Itinerary(47, Streetcar510, Line2),
            Itinerary(44, Streetcar510, Line2),
            Itinerary(30, Walk(30)));

        Assert.Equal([(44, 2), (41, 3)], options.Select(option => (option.Minutes, option.Lines.Count)));
    }

    [Fact]
    public async Task Plans_for_a_wednesday_and_rounds_the_location()
    {
        var urls = new List<string>();
        _factory.Transitous = request =>
        {
            lock (urls)
            {
                urls.Add(request.RequestUri!.ToString());
            }

            return Json("""{"itineraries":[]}""");
        };

        await _phone.PostAsJsonAsync("/api/routes/search", Trip);

        Assert.All(urls, url => Assert.Contains("fromPlace=43.653,-79.398&", url));
        var time = GetTime(urls[0]);
        var local = TimeZoneInfo.ConvertTime(time, TimeZoneInfo.FindSystemTimeZoneById("America/Toronto"));
        Assert.Equal((DayOfWeek.Wednesday, new TimeSpan(7, 45, 0)), (local.DayOfWeek, local.TimeOfDay));
        Assert.InRange(time, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(8));
    }

    [Fact]
    public async Task Uses_the_week_after_when_the_timetable_is_missing()
    {
        // Seen on 2026-12-30: with that week's timetable gone, Transitous offered night buses four days later.
        DateTimeOffset? firstWednesday = null;
        _factory.Transitous = request =>
        {
            var time = GetTime(request.RequestUri!.ToString());
            lock (_factory)
            {
                firstWednesday ??= time;
            }

            return time == firstWednesday
                ? Plan(time.AddDays(4), Itinerary(30, NightBus))
                : Plan(time, Itinerary(44, Streetcar510, Line2));
        };

        var response = await _phone.PostAsJsonAsync("/api/routes/search", Trip);

        var option = Assert.Single((await response.Content.ReadFromJsonAsync<List<RouteOption>>())!);
        Assert.Equal(["ttc-510", "ttc-2"], option.Lines.Select(line => line.Id));
    }

    [Fact]
    public async Task Keeps_trips_that_never_use_the_ttc()
    {
        var option = Assert.Single(await PlanAsync(Itinerary(
            50, Leg("REGIONAL_RAIL", "ca-on-Metrolinx-gotransit_1-LW", "LW", "Lakeshore West", "GO Transit", "", ("A", "x"), ("B", "y")))));

        Assert.Equal("go-lakeshore-west", Assert.Single(option.Lines).Id);
    }

    [Fact]
    public async Task Works_back_from_when_to_arrive()
    {
        string? url = null;
        _factory.Transitous = request =>
        {
            url = request.RequestUri!.ToString();
            var latest = GetTime(url).AddMinutes(-36);
            object[] itineraries =
            [
                // Quicker, but it leaves earlier.
                Itinerary(34, Walk(4), Streetcar510, Walk(6), Line2)(latest.AddMinutes(-4)),
                Itinerary(36, Walk(4), Streetcar510, Walk(6), Line2)(latest),
                // Gets there almost an hour early.
                Itinerary(30, NightBus)(latest.AddMinutes(-50)),
            ];
            return new HttpResponseMessage { Content = JsonContent.Create(new { itineraries }) };
        };

        var response = await _phone.PostAsJsonAsync("/api/routes/search", Trip with { LeaveAt = null, ArriveBy = "08:45" });

        var option = Assert.Single((await response.Content.ReadFromJsonAsync<List<RouteOption>>())!);
        Assert.Contains("&arriveBy=true", url);
        // Five minutes to spare, then a 36-minute trip with 10 minutes on the 510.
        Assert.Equal("08:04", option.LeaveAt);
        Assert.Equal(new ArrivalPlanDto("08:45", 4, 10, 22), option.Arrival);
    }

    [Fact]
    public async Task Does_not_plan_trips_elsewhere()
    {
        // The default handler fails the test if Transitous is called.
        var response = await _phone.PostAsJsonAsync("/api/routes/search", Trip with { To = new(45.5, -73.6) });

        Assert.Empty((await response.Content.ReadFromJsonAsync<List<RouteOption>>())!);
    }

    [Fact]
    public async Task Says_when_the_planner_is_unavailable()
    {
        _factory.Transitous = _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _phone.PostAsJsonAsync("/api/routes/search", Trip)).StatusCode);

        _factory.Transitous = _ => Json("<html>");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _phone.PostAsJsonAsync("/api/routes/search", Trip)).StatusCode);
    }

    [Fact]
    public async Task Rejects_incomplete_searches()
    {
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await _phone.PostAsJsonAsync("/api/places/search", new PlaceSearchRequest(" a "))).StatusCode);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await _phone.PostAsJsonAsync("/api/routes/search", Trip with { From = null })).StatusCode);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await _phone.PostAsJsonAsync("/api/routes/search", Trip with { LeaveAt = "soon" })).StatusCode);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await _phone.PostAsJsonAsync("/api/routes/search", Trip with { ArriveBy = "08:45" })).StatusCode);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await _phone.PostAsJsonAsync("/api/routes/search", Trip with { LeaveAt = null })).StatusCode);
    }

    // Copied from a real Transitous response, without the fields the server ignores.
    private static object Streetcar510 => Leg(
        "TRAM", "ca-on-TTC_510", "510", "Spadina", "TTC", "North - 510 Spadina towards Spadina Station",
        ("Spadina Ave at Dundas St West North Side", "ca-on-TTC_7349"),
        ("Spadina Ave at Nassau St", "ca-on-TTC_7350"),
        ("Spadina Station", "ca-on-TTC_14816"));

    private static object Line2 => Leg(
        "SUBWAY", "ca-on-TTC_2", "2", "Line 2 (Bloor - Danforth)", "TTC", "Line 2 (Bloor-Danforth) towards Kipling Station",
        ("Spadina Station - Westbound Platform", "ca-on-TTC_13854"),
        ("High Park Station - Westbound Platform", "ca-on-TTC_13774"));

    private static object NightBus => Leg(
        "BUS", "ca-on-TTC_300", "300", "Bloor-Danforth", "TTC", "West - 300 Bloor-Danforth", ("A", "ca-on-TTC_1"), ("B", "ca-on-TTC_2"));

    private static object Walk(int minutes) =>
        new { mode = "WALK", duration = minutes * 60, from = new { name = "START" }, to = new { name = "END" } };

    private static object Leg(
        string mode, string routeId, string shortName, string longName, string agency, string headsign, params (string Name, string Id)[] stops)
    {
        var places = stops.Select(stop => new { name = stop.Name, stopId = stop.Id }).ToList();
        return new
        {
            mode,
            duration = 600,
            from = places[0],
            to = places[^1],
            intermediateStops = places[1..^1],
            headsign,
            routeId,
            routeShortName = shortName,
            routeLongName = longName,
            agencyName = agency,
        };
    }

    private static Func<DateTimeOffset, object> Itinerary(int minutes, params object[] legs) =>
        startTime => new { duration = minutes * 60, startTime, legs };

    private static HttpResponseMessage Plan(DateTimeOffset startTime, params Func<DateTimeOffset, object>[] itineraries) =>
        new() { Content = JsonContent.Create(new { itineraries = itineraries.Select(create => create(startTime)) }) };

    private static DateTimeOffset GetTime(string url) => DateTimeOffset.Parse(url.Split("&time=")[1].Split('&')[0]);

    private async Task<List<RouteOption>> PlanAsync(params Func<DateTimeOffset, object>[] itineraries)
    {
        _factory.Transitous = request => Plan(GetTime(request.RequestUri!.ToString()), itineraries);
        var response = await _phone.PostAsJsonAsync("/api/routes/search", Trip);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<RouteOption>>())!;
    }

    private static HttpResponseMessage Json(string body) =>
        new() { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
