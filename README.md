# Dokudy

Enter a budget and see where it can take you: transport, accommodation and daily costs.

## API

You need the .NET 10 SDK and a LiteAPI key: copy `.env.example` to `.env` and set `LITEAPI_KEY`.

```bash
dotnet run --project api/Dokudy.Api
```

Swagger: http://localhost:5080/swagger (development only).

Tests:

```bash
cd api && dotnet test
```

## Where prices come from

- **Accommodation**: LiteAPI, the cheapest offer for the given dates. With a sandbox key the price is marked `sandbox` and may differ from the real one. Prices are requested in euros (LiteAPI returns fewer Ukrainian hotels for hryvnia) and converted at the National Bank of Ukraine rate. Cached for 30 minutes.
- **Transport, food and local travel**: estimates (`estimate`) from `data/cities.json`, as there is no source for them yet. Update `updatedAt` after changing them.

Fields in `data/cities.json`:

- `searchRadius`: accommodation search radius from the city centre, metres;
- `dailyPerPerson`: food and local transport per person per day, UAH;
- `transferPerPerson`: one-way transport surcharge (mountain transfer, border crossing), UAH;
- `transport`: one-way fare, `baseFare + straight-line distance × roadFactor × farePerKm`.

A city without a `destination` block can only be a starting point; one with `originAllowed: false` can only be a destination.

A sandbox key allows 5 requests per second, so the first search can take up to about 20 seconds. With a production key, raise `LiteApi:RequestsPerSecond` in `appsettings.json`.

## Statistics

Anonymous events are stored in SQLite at `api/Dokudy.Api/App_Data/events.db`. No IP addresses, names or emails are saved.
