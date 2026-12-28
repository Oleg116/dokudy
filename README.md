# Dokudy

Enter a budget and see where it can take you: the full route, accommodation and daily costs.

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

## Deployment

The `Dockerfile` builds the frontend and the API into one image. `render.yaml` describes a free [Render](https://render.com) service: create a Blueprint from this repository and enter the API keys when asked. A free service sleeps after 15 minutes without visitors, takes about a minute to wake up, and loses its cache and statistics when it does.

## Where prices come from

- **Accommodation**: LiteAPI, the cheapest offer for the given dates. With a sandbox key the price is marked `sandbox` and may differ from the real one. Prices are requested in euros (LiteAPI returns fewer Ukrainian hotels for hryvnia) and converted at the National Bank of Ukraine rate. Cached for 30 minutes.
- **Tickets, food and local travel**: estimates (`estimate`) from `data/cities.json`, as there is no source for them yet. Update `updatedAt` after changing them.

## Where routes come from

Routes and timetables come from [Transitous](https://transitous.org/sources), cached for 12 hours. Its public API is free for open-source, non-commercial projects only. Before a commercial launch, run your own [MOTIS](https://github.com/motis-project/motis) server. A published app must also send contact details in `Transitous:UserAgent`.

Each route has three durations: scheduled, likely and worst. The last two add the time usually lost at the Ukrainian border, unless the next change is long enough to absorb it. `connectionAtRisk` means a likely delay is longer than that change.

Bus delays come from [Nakordoni](https://nakordoni.eu) when `NAKORDONI_KEY` is set in `.env`: the usual queue for that weekday and hour at the nearest crossing, times the minutes per bus, minus the waiting the timetable already allows for. The worst case is never below the usual delay in `data/cities.json`. Trains, and crossings with little data, use the estimates from that file.

Nakordoni's terms: keep the data for 24 hours at most, show `updatedAt` and a visible "Data by nakordoni.eu" link next to it, and say that it is an estimate, not official information.

## data/cities.json

- `hub`: main station that routes start and end at;
- `searchRadius`: accommodation search radius from the city centre, metres;
- `dailyPerPerson`: food and local transport per person per day, UAH;
- `transport.fares`: ticket price per person, `base + kilometres × perKm`, UAH;
- `transport.borderDelays`: minutes lost at the border on top of the timetable;
- `transport.borderCrossings`: crossings used by buses, with Nakordoni checkpoint IDs for leaving and entering Ukraine.

A city without a `destination` block can only be a starting point; one with `originAllowed: false` can only be a destination.

A LiteAPI sandbox key allows 5 requests per second and Transitous slows down under load, so the first search for a set of dates can take 30 seconds or more. With a production key, raise `LiteApi:RequestsPerSecond` in `appsettings.json`.

## Statistics

Anonymous events are stored in SQLite at `api/Dokudy.Api/App_Data/events.db`. No IP addresses, names or emails are saved.
