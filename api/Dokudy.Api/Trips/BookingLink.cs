using Dokudy.Api.Catalog;
using Dokudy.Api.Pricing;
using Microsoft.AspNetCore.Http.Extensions;

namespace Dokudy.Api.Trips;

public static class BookingLink
{
    public static string For(DestinationInfo destination, int people, DateOnly checkIn, DateOnly checkOut)
    {
        var query = new QueryBuilder
        {
            { "ss", destination.BookingQuery },
            { "group_adults", people.ToString() },
            { "no_rooms", Rooms.For(people).ToString() },
            { "group_children", "0" },
            { "selected_currency", "UAH" },
            { "order", "price" },
            { "checkin", checkIn.ToString("yyyy-MM-dd") },
            { "checkout", checkOut.ToString("yyyy-MM-dd") }
        };

        return "https://www.booking.com/searchresults.uk.html" + query.ToQueryString();
    }
}
