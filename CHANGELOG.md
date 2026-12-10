# Changelog

What changed in cube-cs, newest first. Items marked **[breaking]** require a change in your
application's code, data or configuration, and say which. How this file is kept:
[guidelines/changelog.md](./guidelines/changelog.md).

## Unreleased

## v0.4.0

045525dfc - Concurrent queue workers [breaking]

- `cube:queue -q <queue> --concurrency N`, `Loop(concurrency: N)` and the `concurrency` of
  `WebProcessRunnersConfiguration` (`new Dictionary<Type, int> { [typeof(SendInvoices)] = 4 }`)
  process `N` items of a queue at once; a stop finishes the items in flight.
- [breaking] `Loop()` builds a new instance of the queue for each item, through the injector, in a
  scope of its own: a field of the queue no longer carries over between items, and the queue must
  be buildable by the injector. Move state that must outlive an item, such as a rate limit, into a
  `[Shared]` component.
- With `DatabaseQueueDriver`, a worker that loses an item to another one takes the next item
  instead of waiting as if the queue were empty.

27cb2f6ef - FLAC and Ogg typed as audio

- `MimeTypes.FromFileName()`, and therefore `Response.File()` and uploads, type `.flac` as
  `audio/flac` and `.ogg` as `audio/ogg` instead of `application/octet-stream` and `video/ogg`.
- `MimeTypes.FromContent()` recognises the FLAC signature.

## v0.3.0

14ba087d0 - Query parameters on any route

- `Request.GetQueryRules()` validates the query string on its own, beside the body, and its errors
  join those of the body in the `422`. `ValidatedQuery(key)`, `ValidatedQuery<T>(key)`,
  `ValidateQuery()` and `ValidateQueryAsync()` read it; `IsValid()` and `AssertValid()` check both.
- `make:openapi` documents those rules as query parameters on any route, a `POST` included, and
  `[QueryParameter(name, type)]` documents one for a route without a `Request` class.

5e4f21dbe - Several resources in one response [breaking]

- `[ResourceResponse]` attributes of the same `Status`, each with its `Key`, sit together in one
  object: `{"track": <TrackResource>, "album": <AlbumResource>}`.
- [breaking] Two other response attributes of the same status on one method or class stop
  `make:openapi`, where the last one replaced the others: keep the one you want.

f84afc0ad - Nullable, optional and map keys in JSON examples [breaking]

- `[RawResponse]` and `[ResourceResponse]` take `NullableKeys`, `OptionalKeys` and `MapKeys` for
  their `Json`, and `[MapKeys(...)]` declares the maps of a resource: a map is described as
  `additionalProperties`, from its first value.
- [breaking] Every key of the `Json` of a `[RawResponse]` or `[ResourceResponse]` is required, at
  every level, in the generated document: list in `OptionalKeys` the keys a client may not get.

166edfb98 - Nullable columns in resource schemas

- A resource key fed by a nullable column of its model, or of a loaded relation, is nullable in
  the generated document without `[NullableKeys]`.
- `[NullableKeys]` and `[OptionalKeys]` no longer stop `make:openapi` for a key under a relation the
  response does not load.

ae565a9fb - Loaded relations typed in model responses

- `[ModelResponse(With = ...)]` describes each loaded relation, at every level, as its model or a
  list of it, so client generators keep them.
- A `HasOne` whose key is a non-null column with a foreign key to its target is never `null`,
  in the model schema and once loaded.

## v0.2.0

eba383835 - Large uploads sent in chunks

- `LargeUploadManager` receives a file larger than `MaxBodySize` in numbered chunks: `Start()` opens
  a transfer with an unguessable token, `Find(token)` reopens it, `AddChunkAsync(index, content)`
  stores a chunk and `FinishAsync(chunkCount, filename)` assembles them into an `Upload` you
  `Move()` like a form upload. Your controller declares the routes.
- The assembled `Upload` is typed from its first bytes when they are a known signature, otherwise
  from the extension of `filename`.
- `LargeUploadManagerConfiguration` sets the `Storage` child holding the transfers
  (`LargeUploads`), the maximum size (1 GiB), the maximum number of chunks (10,000) and the
  lifetime of a transfer nobody sends a chunk to (a day). `Start()` and `DeleteExpired()` delete
  the expired transfers.

297fa1ea2 - Partial responses on files

- Every file response (`Response.File`, `Response.Download`, `Route.File`, `StaticServer`,
  `AssetServer`) answers a single `Range: bytes=...` on `GET` with a `206` and only that slice,
  or a `416` past the end; several ranges or a malformed header get the whole file. An `<audio>`
  element can now seek into a large file.
- File responses carry `Accept-Ranges: bytes`, `Content-Length`, `Last-Modified` and an `ETag`,
  and honour `If-Range` with either of them.
- `Response.FileRange` holds the slice a `206` sends, and `ResponseAssert.Body` and `Bytes` read
  only that slice.

## v0.1.1

Documentation only: [guidelines/framework-version.md](./guidelines/framework-version.md) tells the
agents of your application how to read and change its version of cube-cs. Include it from your
`CLAUDE.md`, as [Installation](./docs/01-installation.md) shows.

## v0.1.0

The first pre-release. Its entries are the changes made while preparing it.

fae5289a8 - Validation messages without the received value

- The messages of the built-in rules no longer end with the value received
  (`email must be an email` instead of `email must be an email, got bad`): a large or secret value
  never comes back in a `422` response. A test of your own comparing the full message needs its
  `, got ...` part removed.

e9ad7c72d - The .env file is read as dotenv and Docker Compose read it [breaking]

- [breaking] `Env()` answers the values of the `.env` file as written: `true`, `on` and `yes` are
  no longer `"1"`, and `false`, `off`, `no`, `none` and `null` no longer `""`. Compare with the words
  your file holds, or read booleans through a configuration element.
- [breaking] A variable of the process wins over the `.env` file: remove from the process
  environment what the file must set.
- The `export` prefix is ignored, a `#` after a space starts a comment, double quotes read `\n`,
  `\r`, `\t`, `\"` and `\\`, and a quoted value may span several lines.
- A quote never closed, or text after a closing quote, throws a `FormatException` with the line
  number.

55d5b9be6 - Password hashing with the ASP.NET Core PasswordHasher [breaking]

- [breaking] `PasswordAuthentication` hashes with the `PasswordHasher` of ASP.NET Core Identity
  (PBKDF2-HMAC-SHA512, 210 000 iterations): bcrypt hashes (`$2y$`) no longer verify, so users with
  one must reset their password.
- [breaking] A hash is 84 characters long: widen the password column if it is shorter.
- [breaking] `PasswordAuthentication` loses its `saltField` parameter, and `HashPassword()` its
  `salt` parameter: the hasher salts every hash itself.
- The `BCrypt.Net-Next` dependency is removed.

c0b355421 - Sessions last an hour [breaking]

- [breaking] A session store built without a `lifetime` expires a session after one hour of
  inactivity instead of 24 minutes: give the store a `lifetime` to keep another duration.

39c878f74 - Validation rules read form values [breaking]

- [breaking] `Request.Query` and `Request.Post` keep query and form values as the strings sent:
  `"on"`, `"true"` and `"null"` are no longer turned into `true` and `null`. Validate the request
  with its rules to get typed values.
- [breaking] `Param.Boolean()` refuses a value that is not a true word (`true`, `on`, `yes`, `1`) or
  a false word (`false`, `off`, `no`, `0`), where it read any other value as `false`.
- `Param.Integer()`, `Float()`, `Boolean()`, `Uuid()`, `Date()` and `Datetime()` read the word
  `"null"` as `null`. For an unchecked checkbox, use `Param.Boolean().Default(false)`.

0ff38168f - Route patterns with a time limit

- A custom slug pattern that takes more than 100 ms on a path is read as no match, and logs a
  warning.

987f2837f - URLs limited to 2048 characters

- `Param.Url()` refuses a value longer than 2048 characters.

19f821ba9 - Forged session cookies ignored

- A session cookie that is not 64 lowercase hexadecimal characters starts a new session, without
  reaching the session store.

048bc0ada - No body on informational, 204 and 304 responses [breaking]

- A response with status 1xx, 204 or 304 is sent without a body.
- [breaking] `Response.Continue()`, `SwitchingProtocols()`, `Processing()`, `EarlyHints()`,
  `UseProxy()` and `Unused()` are removed, and `StatusCode.Unused` too: none of them can be a final
  response. `Response.NotModified()` takes no content anymore: drop its argument.

a780102d6 - Static files on GET and HEAD only

- `StaticServer` serves its files on `GET` and `HEAD` only, and lets other methods through to the
  routes.

e9b12b883 - OPTIONS answers with an Allow header

- An `OPTIONS` request on a path with routes answers `204` with an `Allow` header listing their
  methods, and `404` on a path without any route.

0a47ebdbc - HEAD wherever GET is served

- A route serving `GET` serves `HEAD` too. A `405` and the CORS `Access-Control-Allow-Methods`
  header list `HEAD` next to `GET`.

8181063ec - Unreadable request bodies answer 400

- A malformed or truncated multipart body, a form over the form limits, or a body shorter than its
  announced length answers `400` instead of `500`, without logging an error.
