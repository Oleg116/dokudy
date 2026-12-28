using Dokudy.Api.Catalog;
using Dokudy.Api.Routing;

namespace Dokudy.Api.Tests;

public class JourneyTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 8, 8, 0, 0, TimeSpan.FromHours(2));
    private static readonly BorderDelay Delay = new(LikelyMinutes: 60, WorstMinutes: 180);

    private static Leg Leg(int from, int to, BorderDelay? border = null, LegMode mode = LegMode.Train) =>
        new(mode, null, null, new("A", 0, 0, true), new("B", 0, 0, true), Start.AddMinutes(from), Start.AddMinutes(to), 0, border);

    private static (int, int, int, bool) Times(params Leg[] legs)
    {
        var journey = new Journey(legs);
        return (journey.ScheduledMinutes, journey.LikelyMinutes, journey.WorstMinutes, journey.ConnectionAtRisk);
    }

    [Fact]
    public void Without_a_border_every_duration_is_the_scheduled_one() =>
        Assert.Equal((300, 300, 300, false), Times(Leg(0, 200), Leg(220, 300)));

    [Fact]
    public void Border_delay_on_the_last_leg_is_added_in_full() =>
        Assert.Equal((200, 260, 380, false), Times(Leg(0, 200, Delay)));

    [Fact]
    public void Long_change_absorbs_the_likely_delay() =>
        Assert.Equal((400, 400, 580, false), Times(Leg(0, 200, Delay), Leg(290, 400)));

    [Fact]
    public void Short_change_after_the_border_is_a_risk() =>
        Assert.Equal((400, 460, 580, true), Times(Leg(0, 200, Delay), Leg(230, 400)));

    [Fact]
    public void Walking_to_the_next_stop_eats_into_the_change() =>
        // 70 minutes between trains, 20 of them on foot.
        Assert.True(new Journey([Leg(0, 200, Delay), Leg(200, 220, mode: LegMode.Walk), Leg(270, 400)]).ConnectionAtRisk);

    [Fact]
    public void Missing_a_city_bus_is_not_a_risk() =>
        Assert.Equal((230, 290, 410, false), Times(Leg(0, 200, Delay), Leg(210, 230, mode: LegMode.Local)));

    [Fact]
    public void City_transport_on_the_way_to_the_next_train_eats_into_the_change() =>
        // 70 minutes between trains, 20 of them on the metro.
        Assert.True(new Journey([Leg(0, 200, Delay), Leg(205, 225, mode: LegMode.Local), Leg(270, 400)]).ConnectionAtRisk);
}
