using Dokudy.Api.Catalog;

namespace Dokudy.Api.Trips;

/// <summary>A validated request. Null Nights means "find the longest affordable trip".</summary>
public sealed record TripQuery(int Budget, City Origin, int People, int? Nights, DateOnly CheckIn, bool DatesAssumed, bool IncludeDailyCosts);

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
                request.CheckIn ?? DefaultCheckIn(today), request.CheckIn is null, request.IncludeDailyCosts), errors);
    }

    /// <summary>The first Friday at least two weeks away.</summary>
    public static DateOnly DefaultCheckIn(DateOnly today)
    {
        var date = today.AddDays(14);
        return date.AddDays(((int)DayOfWeek.Friday - (int)date.DayOfWeek + 7) % 7);
    }
}
