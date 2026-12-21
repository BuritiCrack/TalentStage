# Optional event coordinates

`Place` remains the required written address. Existing address-only events remain valid;
coordinates do not replace the address and no address geocoding is performed.

Send the existing event payload to `POST /api/events/full` or `PUT /api/events/full`,
including `id` for updates. For example:

```json
{
  "name": "Team meeting",
  "description": "Arrival at the main entrance",
  "place": "Main entrance, Bogotá",
  "latitude": 4.60971,
  "longitude": -74.08175,
  "startDate": "2030-01-01T08:00:00",
  "endDate": "2030-01-01T18:00:00",
  "paymentDate": "2030-01-02T00:00:00",
  "mealType": "Lunch",
  "payment": 100
}
```

- Omit both coordinates, or send both as `null`, for address-only events.
- Both must be finite numbers: latitude from -90 to 90 and longitude from -180 to
  180, inclusive. Zero is a valid coordinate, not an absent value.
- Partial pairs, out-of-range values and nonfinite JSON inputs are rejected with
  HTTP 400. Rejected updates do not change the saved event.
- Updates are full replacements, not patches: both `null` (or both omitted) clear
  a saved coordinate pair. Continue sending all other required event fields.
- Successful writes and `GET /api/events/{id}`, `GET /api/events` and
  `GET /api/events/full` return `latitude` and `longitude`, including `null` when absent.
- Inherited `POST /api/events` and `PUT /api/events` enforce the same coordinate
  rules while retaining their existing generic entity behavior. Use the `full`
  write routes for the existing photo handling workflow. Authentication is unchanged.

## Database rollout

`20260721000000_AddEventCoordinates` adds only nullable SQL Server `float` columns
`Latitude` and `Longitude` to `Events`, without defaults or data rewrites. Existing
rows have no coordinates. The prior nullable workgroup capacity model is retained.
The EF Core 9.0.6 designer and snapshot accompany the migration; dependencies and
.NET 8 targets are unchanged.

**The migration has not been applied to any database.** Apply it only through a
separately authorized deployment process before running the updated backend
against SQL Server. Rollback removes the two columns and loses saved coordinates.
Tests use isolated InMemory state and generate migration SQL without connecting
to a database; they do not establish live SQL Server deployment behavior.
