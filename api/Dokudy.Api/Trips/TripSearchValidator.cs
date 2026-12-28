using Dokudy.Api.Catalog;

namespace Dokudy.Api.Trips;

/// <summary>A validated request. Null Nights means "find the longest affordable trip".</summary>
/// <param name="CheckIn">The day the trip starts.</param>
/// <param name="Nights">Nights away from home, including any spent on the way there.</param>
public sealed record TripQuery(int Budget, City Origin, int People, int? Nights, DateOnly CheckIn, bool DatesAssumed, bool IncludeDailyCosts,
    City? Destination = null);

public static class TripSearchValidator
{
    public const int MaxBudget = 1_000_000;
    public const int MaxPeople = 8;
    public const int MaxNights = 30;

    public static (TripQuery? Query, Dictionary<string, string[]> Errors) Validate(
        TripSearchRequest request, CityCatalog catalog, DateOnly today)
    {
        var errors = new Dictionary<string, string[]>();
        var origin = catalog.Find(request.Origin);

        if (request.Budget is < 1 or > MaxBudget)
            errors["budget"] = [$"Бюджет має бути від 1 до {MaxBudget} грн."];
        if (origin is not { OriginAllowed: true })
            errors["origin"] = ["Невідоме місто виїзду. Список є в GET /api/origins."];
        var destination = request.Destination is null ? null : catalog.Find(request.Destination);
        if (request.Destination is not null && destination?.Destination is null)
            errors["destination"] = ["Невідоме місто. Список є в GET /api/destinations."];
        else if (destination is not null && destination == origin)
            errors["destination"] = ["Місто поїздки збігається з містом виїзду."];
        if (request.People is < 1 or > MaxPeople)
            errors["people"] = [$"Кількість людей має бути від 1 до {MaxPeople}."];
        if (request.CheckIn < today)
            errors["checkIn"] = ["Дата заїзду вже минула."];

        var nights = request.Nights;
        if (request.CheckOut is { } checkOut)
        {
            if (request.CheckIn is not { } checkIn)
            {
                errors["checkOut"] = ["Щоб вказати дату виїзду, потрібна дата заїзду."];
            }
            else
            {
                var between = checkOut.DayNumber - checkIn.DayNumber;
                if (between is < 1 or > MaxNights)
                    errors["checkOut"] = [$"Між датами має бути від 1 до {MaxNights} ночей."];
                else if (nights is not null && nights != between)
                    errors["nights"] = ["Кількість ночей не збігається з датами."];
                nights = between;
            }
        }
        else if (nights is < 1 or > MaxNights)
        {
            errors["nights"] = [$"Кількість ночей має бути від 1 до {MaxNights}."];
        }

        return errors.Count > 0
            ? (null, errors)
            : (new TripQuery(request.Budget, origin!, request.People, nights,
                request.CheckIn ?? DefaultCheckIn(today), request.CheckIn is null, request.IncludeDailyCosts, destination), errors);
    }

    /// <summary>The Friday of next week, so next weekend.</summary>
    public static DateOnly DefaultCheckIn(DateOnly today)
    {
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        return monday.AddDays(7 + 4);
    }
}
