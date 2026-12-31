# Root folder API contract

Use the existing authenticated Runarr v1 API under the configured URL base. Requests use the normal API credentials. Require authentication for every operation. Return JSON in camel case and disable response caching. The UI uses [createAjaxRequest](../../../frontend/src/Utilities/createAjaxRequest.js) with relative paths.

| Method | Path | Success | Expected failure |
| --- | --- | --- | --- |
| GET | `/api/v1/rootfolder` | 200 with all rows ordered by path, including unavailable roots. Empty list is `[]`. | A failed database read is an error, never an empty success. |
| GET | `/api/v1/rootfolder/{id}` | 200 with one observed root | 404 if absent |
| POST | `/api/v1/rootfolder` | 201 with the new root and Location pointing to its item route | 400 for invalid, inaccessible, timed-out or duplicate paths |
| DELETE | `/api/v1/rootfolder/{id}` | 200 with an empty body after deleting one record | 404 if absent |

Item IDs are positive integers. Unauthenticated requests receive 401. Unexpected persistence failures use the existing server error handling. A failed disk check for an existing root affects that row alone. There is no PUT, bulk edit, path discovery from connected apps or page-wide configuration save.

## Create

The only writable field is `path`. Bind a dedicated create request. Ignore any supplied ID, status or comparison key. Apply the [validation rules](../data-model.md#validation-and-identity) to typed and browsed paths alike.

```json
{"path":"/media/tv/"}
```

An example response has Location ending in `/api/v1/rootfolder/7`. Reuse the successful observation from creation.

```json
{"id":7,"path":"/media/tv","accessible":true,"freeSpace":1073741824}
```

## List and detail

GET by ID returns one object with the same shape. An unavailable path remains addressable. A missing `freeSpace` means unknown. Zero is a measured value.

```json
[
  {"id":3,"path":"/media/anime","accessible":false},
  {"id":4,"path":"/media/films","accessible":true,"freeSpace":0},
  {"id":6,"path":"/media/series","accessible":true},
  {"id":7,"path":"/media/tv","accessible":true,"freeSpace":1073741824}
]
```

## Errors and concurrency

For path validation failures use the standard 400 validation array. The UI needs a safe human-readable reason. Example fields for a duplicate follow.

```json
[{"propertyName":"Path","errorMessage":"This root folder is already configured."}]
```

A race between two valid creates for the same normalized path yields one 201 and one 400. Malformed request bodies may use the framework’s 400 format. Treat unexpected responses as failures and offer a refresh. Do not display raw error bodies. A removal never probes or changes the directory.

Document the four operations and status codes in the generated [v1 schema](../../../src/Runarr.Api.V1/openapi.json). Leave the existing `/api/v1/filesystem` picker contract unchanged.
