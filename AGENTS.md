# Etherna SDK .Net

Etherna SDK .Net is a set of **.NET client libraries** (NuGet packages) to consume the Etherna services APIs (Credit, Gateway, Index, SSO) — it is a library solution, not a runnable application. NSwag-generated HTTP clients are wrapped behind clean, hand-written client interfaces; companion `Tools.*` packages provide utilities for Etherna videos, universal file/URI handling, and blockchain tokens.

## Build, run, test

Source projects multi-target **net9.0 and net10.0** (test projects target net10.0 only). There is no `Directory.Build.props`: every `.csproj` carries its own full property block — `TreatWarningsAsErrors=true`, `AnalysisMode=AllEnabledByDefault`, `Nullable=enable`, `EnableNETAnalyzers=true`, `IsAotCompatible=true` (on every package but `EthernaSdk.Tools.Tokens`, built on Nethereum) — warnings break the build. When adding a project, copy the property block from an existing one, and give it its own `PackageId`.

```bash
dotnet restore EthernaSdk.sln
dotnet build EthernaSdk.sln -c Release
dotnet test --solution EthernaSdk.sln -c Release                                                                         # runs all xUnit test projects
dotnet test --project test/EthernaSdk.Tools.Video.UnitTests                                                              # single project
dotnet test --project test/EthernaSdk.Tools.UniversalFiles.Tests --filter "FullyQualifiedName~BasicUUriTest"             # single class
dotnet test --project test/EthernaSdk.Tools.UniversalFiles.Tests --filter "FullyQualifiedName~BasicUUriTest.GetUriKind"  # single test
dotnet publish test/EthernaSdk.AotCompatibility -c Release -r linux-x64                                                  # Native AOT gate, then run the binary
```

Tests run on **xUnit.net v3 over Microsoft Testing Platform**: `global.json` sets it as the `dotnet test` runner (VSTest mode is gone, and with it `Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio`), so a project or a solution is passed with `--project`/`--solution`, never positionally. Each test project is an executable (`OutputType` `Exe`) referencing `xunit.v3`. Filter inside one project: on the whole solution, a project where the filter matches no test fails the run with exit code 8. The xUnit analyzers run under `TreatWarningsAsErrors`: a call taking a `CancellationToken` gets `TestContext.Current.CancellationToken` (xUnit1051).

**Native AOT compatibility** is verified by an AOT publish of the `test/EthernaSdk.AotCompatibility` probe, which roots every library but `Tools.Tokens` and fails on any trim/AOT warning, followed by its native binary, a smoke test of the AOT-sensitive paths. Run both after touching JSON serialization, a third-party dependency, or after regenerating the NSwag clients: [doc/NativeAot.md](doc/NativeAot.md) has the constraints, the manual fixes the generated clients need, and the third-party exemptions.

There is nothing to "run": to exercise the clients use the projects under `samples/` (`ConsoleUserClientSample`, `ConsoleInternalClientSample`, `AspNetCoreInternalClientSample`).

`nuget.config` adds the `ethernaNuget` feed (https://nuget.etherna.io/v3/index.json, Etherna's own NuGet server) next to nuget.org — prerelease dependencies like `Etherna.SwarmSdk`/`Etherna.SwarmSdk.Client` come from there. Versioning is automatic via **GitVersion** (`mode: ContinuousDeployment`, `GitVersion.MsBuild` in every package project). SourceLink comes from the .NET SDK, which includes it since .NET 8: no project references the `Microsoft.SourceLink.GitHub` package, whose recent versions also bring build targets that warn on the net9.0 target. The NuGet audit runs at every restore, and with the warnings as errors a vulnerable package, even a transitive one, breaks the build: `EthernaSdk.Internal` and `EthernaSdk.UsersCommon` reference `Microsoft.Bcl.Cryptography` 10.0.16 directly, above the vulnerable 10.0.2 (CVE-2026-128145) that `Microsoft.IdentityModel.Tokens` brings through the Etherna Authentication packages, and so do the projects that depend on them. The reference can go once that chain brings a patched version. CI (`.github/workflows/`): pushes to `dev` and `release/**` build, test, pack and push unstable packages to nuget.etherna.io; tags `v*.*.*` push stable packages to NuGet. Both deploys depend on `aot-compatibility.yml` (the AOT publish and the smoke test), which also runs on every pull request and on pushes to `main`.

## Architecture

Solution `EthernaSdk.sln`. Project folders are named `EthernaSdk.*` but root namespaces use `Etherna.Sdk.*`; under the root, namespace mirrors the folder path. The packages are published as `Etherna.Sdk.*` too: every packable `.csproj` pins its `PackageId`, the project name with `Etherna.Sdk.` in place of `EthernaSdk.` (`EthernaSdk.Users.Credit` ships as `Etherna.Sdk.Users.Credit`). Without it NuGet names the package after the project, outside the `Etherna.` prefix reserved on nuget.org for the `etherna` account. Assembly names stay the project names, which is what `[InternalsVisibleTo]` refers to.

- **`src/EthernaSdk.{Credit,Gateway,Index,Sso}.Common`** (`Etherna.Sdk.<Service>`) — Each contains only the NSwag-generated client under `GenClients/` (namespace `Etherna.Sdk.<Service>.GenClients`, file `NSwagEtherna<Service>Client.cs`). Generated code: regenerate instead of editing by hand (see below), but for the Native AOT fixes of [doc/NativeAot.md](doc/NativeAot.md), re-applied after each regeneration; the source-generated JSON context and the hooks of the clients live beside it, in the hand-written `NSwagEtherna<Service>Client.Aot.cs`.
- **`src/EthernaSdk.UsersCommon`** (`Etherna.Sdk.Users`) — The user-clients builder (`IEthernaUserClientsBuilder`/`EthernaUserClientsBuilder`), the `ServiceCollectionExtensions` entry point `AddEthernaUserClients`, and `IEthernaUserClient`, the base interface of the user clients: its `AuthenticatedUser` is the user a client calls its service as, the `IEthernaOpenIdConnectClient` of `Etherna.Authentication`, so that a component receiving only a client knows the user. Authentication comes from `Etherna.Authentication.Native`, which registers both sign-in flows together ("oauth code" and "api key", with access-token expiration management); the flow is chosen only at sign-in time via the `IEthernaSignInService.SignInAsync()` / `SignInAsync(apiKey)` overloads, with no registration-time commitment. The api scopes requested at sign-in are either the custom `scopes` passed to `AddEthernaUserClients`, as they are, or the default ones, those of the registered clients: no public API adds a scope one at a time. Each `AddEtherna<Service>Client` requests the default scope of its service (`EthernaScopes.UserApi*`) through the internal `TryAddEthernaUserDefaultApiScope`, which adds it to the `OpenIdConnectOptions` of both sign-in schemes (`EthernaNativeDefaults.CodeAuthenticationScheme`, `ApiKeyAuthenticationScheme`) and returns `true`, or, when the builder carries custom scopes (`EthernaUserClientsBuilder.HasCustomScopes`), leaves the container untouched and returns `false`. Etherna.Authentication.Native reads the scopes to request from those options when it builds the sign-in services, after every registration: a new user client requests its scope the same way, and the sign-in tests of `EthernaUserClientsBuilderExtensionsTest` (`Users.Gateway.Tests`) guard that behaviour of the library across its updates.
- **`src/EthernaSdk.Users.{Credit,Gateway,Index,Sso}`** (`Etherna.Sdk.Users.<Service>`) — The public per-service clients for user applications. `Clients/` holds the interface + implementation pair (`IEthernaUserSsoClient`/`EthernaUserSsoClient`, …); every client interface extends `IEthernaUserClient`, the implementation takes the `IEthernaOpenIdConnectClient` as its first constructor parameter, and the registration (the index factory too) passes the one of the container: it reads the sign in of the same container whose access token the shared `HttpClient` sends, so the exposed user is the one the client calls as, also when the sign in follows the build of the client. A new user client does the same. `Models/` holds the public wrapper models; `Extensions/EthernaUserClientsBuilderExtensions.cs` adds the per-service registration (`AddEthernaCreditClient`, `AddEthernaGatewayClient`, `AddEthernaIndexClient`, `AddEthernaSsoClient`), declared in the `Etherna.Sdk.Users` namespace via `// ReSharper disable CheckNamespace` so all registrations are reachable from one using. `Users.Gateway` also has `Services/GatewayService` (higher-level gateway operations, e.g. postage batch creation/waiting), with an optional `dryMode` on `AddEthernaGatewayClient`. `GatewayService` funds and defunds the download traffic of a resource and lists the resources the user funds, which only the Etherna Gateway does: `IsResourceDownloadFundingSupported` tells it beforehand, and with the Bee api compatibility the three methods throw `NotSupportedException`, so a consumer needs neither the gateway client nor the Swarm client for them. The gateway keeps a funded resource by the reference it receives, and funds a download when the reference the download requests is that one: a resource is funded by its whole reference, since the hash alone of an encrypted reference matches no download, and the gateway client asks and answers by `SwarmReference`, never by `SwarmHash`. `AddEthernaGatewayClient` builds the `ISwarmClient` over the shared named `HttpClient`, lifting the timeout of that one instance to infinite: the `SwarmClient` bounds every call by the class of its operation (`SwarmClientTimeouts`, overridable through the `timeouts` parameter) and refuses an `HttpClient` with a shorter timeout, while the REST clients keep the consumer's timeout. A node that misses its bound surfaces as `SwarmClientTimeoutException` (a `TimeoutException`). There is no default index, so no registered `IEthernaUserIndexClient`: `AddEthernaIndexClient` takes no url and registers `IEthernaUserIndexClientFactory`, whose `Create(Uri)` builds the client of an index on its base url (`DefaultIndexUrl` is the one of the Etherna index), over the shared named `HttpClient`, so an application uses several indexes at the same time. The index client calls only its index, and needs no Swarm client: the thumbnails of a video preview are given as the index declares them, at their uri in the manifest of the video, and their `ContentSwarmReference` is not resolved on Swarm (the index gives the thumbnail of a v1 manifest by its reference, which is kept). The factory implementation is internal; every client it creates sends the user access token to its index.
- **`src/EthernaSdk.Internal`** (`Etherna.Sdk.Internal`) — Service-to-service clients (`EthernaInternalCreditClient`, `EthernaInternalSsoClient`) for internal worker applications only, with their registration: `AddEthernaInternalClients` + `IEthernaInternalClientsBuilder`, usable by any host (ASP.NET Core, worker, console). The "client credentials" flow comes from `Etherna.Authentication.ClientCredentials`, which registers the token management and builds the token endpoint from the SSO base url. Each internal client has its own token client and its own named `HttpClient` (the `EthernaInternalCreditHttpClientName` and `EthernaInternalSsoHttpClientName` constants of `EthernaInternalClientsBuilder`): a shared one would carry the token handlers of both, and send to both services the token of the client registered last. Keep it so when adding a client.
- **`src/EthernaSdk.Tools.Video`** (`Etherna.Sdk.Tools.Video`) — Tools to build, serialize and parse Etherna video manifests (`VideoManifestService`, `HlsService`); versioned manifest DTOs under `Serialization/Dtos/` (`Manifest1/`, `Manifest2/`, `PersonalData1/`). A manifest is the Swarm representation of the metadata of an entity, which can be made of several files: today a video, tomorrow also a generic file, an image or a 3D model. Manifests are versioned, read and written with backward compatibility, and agnostic of the domain of the applications using them. An Etherna manifest (the `preview` and `details` files) holds only the entry points of the publication; the Swarm mantaray manifest holding it lists every file, with its content type, as the traverser needs to pin them. `CreateVideoManifestChunksAsync` writes both into a local directory, counting every chunk in one postage stamp issuer, the caller's or a new one, and compacts them with the level it is given: each chunk tries up to that many keys to land in the bucket of the issuer with fewer collisions, so that the batch holding them needs less depth. The preview and details files are then encrypted with a key derived from their content and referenced with it, while the nodes of the mantaray manifest stay plain chunks and choose their obfuscation key, so the reference of the manifest stays plain. A compacted manifest is read as any other. A reader that knows the domain rebuilds the whole publication from the entry points (the segments of an HLS stream from its playlists): building a manifest from a domain model, and rebuilding the domain model from a manifest, live outside the manifest layer. So reading a published manifest gives what it declares: `Services/SwarmResourceReader` reads its files (preview, details) through the `IUFileProvider` when the caller passes one — a Swarm file is then served whole by the bzz endpoint, one request per file — and chunk by chunk through the chunk store otherwise, and nothing else is read. The entries of a v2 manifest (sources, thumbnails, captions) are reached at their uri in the manifest: their `ContentSwarmReference` is not resolved and stays `null`, so a read manifest can't be written again as it is (`CreateVideoManifestChunksAsync` refuses an entry without its reference), and no HLS segment is looked for. A v1 manifest refers its contents directly by reference, which the read keeps: a v1 thumbnail source that isn't a reference is a validation error. Manifests and personal data are (de)serialized through the source-generated `ManifestJsonSerializerContext` (written documents) and `PublishedManifestJsonSerializerContext` (published manifests, case-insensitive), never by reflection. `HlsService` reads the playlists with `Serialization/HlsPlaylistParser`, an internal parser of RFC 8216 with no reflection. A master playlist is one that lists variant streams (`#EXT-X-STREAM-INF`), each with its uri on the line after its tag, the resolution it declares and its audio group (`AUDIO`), and its renditions (`#EXT-X-MEDIA`), each with its type, its group and the uri of its playlist when it has one, given as the public `HlsMasterPlaylist`, `HlsStreamInfo` and `HlsRenditionInfo`: the i-frame streams are not variants, and are not read. A stream without resolution, as the audio only one FFmpeg lists beside an audio rendition of MPEG-TS segments, is not a video variant, and its encoding is refused. An audio rendition with a uri has the audio the variants share, as FFmpeg writes it with `-hls_segment_type fmp4` and an `agroup` in `-var_stream_map`: it is an `HlsAudioRendition` of the encoding (`AudioRenditions`), its playlist and its files read as the ones of a stream, and counted in the size of the encoding, not in the ones of the variants. A playlist that several groups share, as the same audio for the streams of two codecs, is one rendition. A rendition without uri has its media in the variant streams, and one with a uri of another type (video, subtitles) is refused, since its media would be left out of the video. The files of a media playlist are its media initialization sections (`#EXT-X-MAP`) and its segments, in order, each file once (the byte ranges of a single file, an initialization section in the file of the segments, the initialization sections of the discontinuities), whatever its keys: a key is not a file of the stream. A byte range, of a segment (`#EXT-X-BYTERANGE`) or of an initialization section (`BYTERANGE`), is a part of its file, which is listed whole. So a fragmented MP4 stream, as FFmpeg writes it with `-hls_segment_type fmp4`, has its initialization section among the files of its variant: resolved as its segments, uploaded, and counted in the size of the variant. A media playlist without segments, also when it has an initialization section, is refused. The parser follows the grammar of the RFC: a text that doesn't start with `#EXTM3U`, a stream tag without its uri, a rendition without a known `TYPE` or without `GROUP-ID`, a stream of an audio group that no audio rendition declares, a segment uri without its `#EXTINF`, an initialization section without its `URI`, a byte range that isn't a length with an optional `@` offset, both decimal integers, or an attribute list out of the grammar throw a `FormatException` naming the line, while blank lines, comments, CRLF line endings, a byte order mark and the whitespace around a line are tolerated. It resolves the uris in a playlist against the playlist's directory (RFC 8216): with `BasicUUri.Combine` on its parent directory for a local or online playlist, with `SwarmUUri.Combine` on the directory of its address for a Swarm one, and the Swarm address of each file the same way. So the streams and segments of an online playlist are online, an absolute uri of the playlist's domain is kept (a local playlist can't list an online stream), and `EncodingDirectoryPath` is the directory as a uri: a local path, or an url or a Swarm address ending with '/'. `Video` (`Models/`) is the video an application publishes: its title and its description, its encoding, its thumbnails and its subtitles. Its duration is the one of its encoding, and its aspect ratio the one of its widest variant, while the thumbnails have their own, the one of the widest image. An application extends it with what it knows more of a video. `Services/VideoMappingService` maps the domain to the manifests and back, outside the manifest layer. `BuildVideoAsync` rebuilds the video of a published manifest of schema version 2, from its entry points: the files stay on Swarm, built with the file provider and each with its reference, the master playlist of an Hls encoding leads to its streams and its audio renditions, and each of them to its initialization sections and its segments, a variant of an Mp4 one takes its height from the quality of its source and its width from the aspect ratio of the manifest, rounded, and the thumbnails take their data from the manifest, with the height the aspect ratio gives (exact for the widest image, the one the ratio of a video comes from). So mapping the rebuilt video again gives the same manifest, and writes no file. A manifest that is not valid, of another schema version, without thumbnail, or whose sources are not a single Hls or Mp4 encoding is refused. `BuildVideoManifest` builds the manifest that publishes a video, with the owner, the dates and the personal data the caller gives. It needs every file of the video on Swarm, with its reference, and names the first one that has none. The master playlist of an Hls encoding is its first source, with size 0, and the initialization sections and the segments of each stream are the additional files of its source, for the mantaray manifest, with the content type of their extension (`.ts` an MPEG-TS segment, `.mp4` and `.m4s` a fragmented MP4 initialization section and segment). An audio rendition is a source after the variants, without quality, with its size, and its files are its additional files as the ones of a stream. Two variants of the same height, as an AV1 one and its H.264 fallback, have the same quality, and are told apart by their path. The Dapp doesn't read the quality of an Hls source: it recognizes the master, the audio only source and the height of a stream by the path (the regexes of `@etherna/sdk-js`: a master ends with `master.m3u8` or `manifest.m3u8`, an audio only source with `audio/playlist.m3u8` or `audio.m3u8`, a stream with its height, as `720p/playlist.m3u8`), so these paths come from the encoder, as FFmpeg writes them with `name:audio` and `name:720p` in `-var_stream_map`. The path of a source is the one of its file relative to the directory of the encoding, with '/' on every system. Inside the tools the simple name `Video` is the namespace, outside `Models`: the type is written `Models.Video`. The files of a video are `FileBase` files of the universal files: `SubtitleFile` adds the label and the language of a track, `ThumbnailFile` the blurhash, the sizes and the type of an image. The SDK decodes no image: the caller of `ThumbnailFile.BuildNewAsync` reads those data with the image library of its choice.
- **`src/EthernaSdk.Tools.UniversalFiles`** (`Etherna.Sdk.Tools.UniversalFiles`) — The `UUri`/`UFile` abstraction over local, online and Swarm resources (`UUriKind` flags, `UFileProvider`). A string converts implicitly to a `BasicUUri` and to a `SwarmUUri` (`FromString`, the named alternate CA2225 asks for), built as their constructors build it by default, with every uri kind allowed: a uri restricted to some kinds is built with the constructor. `SwarmUUri` needs a conversion of its own although a string converts to a `SwarmUri`, since C# doesn't chain two user-defined conversions. On a file provider a string goes to `BuildNewUFile(BasicUUri)`, the method of the interface, before the `SwarmUUri` extension: a Swarm file is built from a `SwarmUUri`. `BasicUUri.Combine` and `SwarmUUri.Combine` combine uris as a base and the uris relative to it: the last uri that can only be absolute is kept as it is, a relative one is appended to the directory of the combination. Every uri must be in a domain the combination can be in, absolute or relative: a local uri and an online one don't combine, and after an online url a rooted path keeps its host. A base is a directory the way its domain writes directories, in `Combine` as in `ToAbsoluteUri`: a local one always (`Path.GetFullPath` takes it so, and `TryGetParentDirectoryAsAbsoluteUri` writes it without a trailing separator), an online or Swarm one only with a trailing '/', since a client can't tell a file from a directory: without it the base is a file, and a relative uri replaces its last segment as RFC 3986 resolves it. A `BasicUUri` pair is combined as online uris only when it can only be online (an online absolute uri, or kinds restricted to online), and as paths otherwise, without assuming a domain, in the domains both can be in: so `dir` + `file.txt` gives `dir/file.txt`, still local or online relative, while restricted to online it gives `file.txt`. The parent directory of an online uri (`TryGetParentDirectoryAsAbsoluteUri`) is built from its parsed segments, so a query or an escaped character doesn't cut it. A file its location doesn't find answers `false` to `ExistsAsync` and throws an `IOException` from `GetByteSizeAsync`, whatever its kind: a Swarm node says so with no headers (`ISwarmClient.TryGetFileHeadersAsync` returns `null` on a 404), which is not a failed request and is not logged. An online file is read with a GET of a client of the `IHttpClientFactory`: `ReadToStreamAsync` answers as soon as the headers arrive, with an `HttpResponseStream` that reads the content as it arrives and disposes the response together with itself, so the caller releases the connection by disposing the stream; the other reads take the whole content with the response, so a download failed midway is a failed request, answered with `false` or an `IOException` like a refused one. `ExistsAsync` and `GetByteSizeAsync` send a HEAD first: a successful answer finds the file, and gives its size when it declares a `Content-Length`; a refused or failed one, or a size not declared, makes them download the file instead. Only a successful answer is read: a refused one declares the length of its error page. The name of a file (`TryGetFileNameAsync`) is a single segment, and a directory has none: for an online file it is the last segment of the path of its url, unescaped, without the query and the fragment, but with the separators it escapes (`%2F`, `%5C`) kept escaped. `ToLocalUFileAsync` copies a file under its name in a new temporary directory, with the characters the local system refuses in a file name replaced by '_': the name comes from whoever published the file, as the metadata of a Swarm file. A file with no name, or with a name that would be the directory itself (`.`, `..`), is copied to a temporary file. `FileBase` is a universal file whose size and name are read once, with the reference it has on Swarm when it is there: the other tools build their files on it (the files of a video encoding, `SubtitleFile`, `ThumbnailFile`). It is built in one call from the file provider (`Extensions/UFileProviderExtension`): `BuildFileAsync` from a uri, `BuildLocalFileAsync` from a path, `BuildSwarmFileAsync` from a Swarm address. A file that is on Swarm gets its reference there, resolved through a chunk store, so that an upload knows it as already on Swarm: at its own address for a Swarm file, at the address given beside its uri for a file read elsewhere, as `HlsService` does for the streams and the segments of a playlist. The three builders have their own names, since a string converts implicitly to a Swarm address: an overload taking a path would read an address as a path.
- **`src/EthernaSdk.Tools.Tokens`** (`Etherna.Sdk.Tools.Tokens`) — Blockchain token utilities on Nethereum (e.g. `UniswapService` pool price reads).
- **`test/`** — xUnit v3 + Moq: `EthernaSdk.Internal.Tests`, `EthernaSdk.Tools.UniversalFiles.Tests`, `EthernaSdk.Tools.Video.UnitTests`, `EthernaSdk.Users.Gateway.Tests`, `EthernaSdk.Users.Index.Tests`. `EthernaSdk.AotCompatibility` is not a test project: it is the Native AOT probe, published by CI and run as a native binary.

### Key cross-cutting points

- **Generated clients are never exposed.** The adapter pattern is the central design: public clients wrap the NSwag `GenClients` types behind hand-written interfaces, and generated DTOs are converted into public wrapper models with `internal` constructors (e.g. `PrivateUserInfo(PrivateUserDto)`). Access across assemblies is granted by `[InternalsVisibleTo]` in `Properties/AssemblyInfo.cs` (the `*.Common` projects expose internals to the `Users.*`/`Internal` projects, `UsersCommon` to the four `Users.*` projects, and the `Tools.*` projects to their test projects) — extend those attributes when a new project needs them. Assemblies also declare `[CLSCompliant(false)]`.
- **Regenerating clients.** Run `nswag run tools/etherna-<service>-api.nswag` (NSwagStudio on Windows, NSwag CLI elsewhere) against a locally running instance of the service — the OpenAPI `url` in each `.nswag` file points to the service's localhost dev port. Output goes to the matching `*.Common/GenClients/` folder. Watch out: `tools/etherna-credit-api.nswag` still has the pre-rename output path `src/EthernaSdk.Credit/` — make sure the regenerated file lands in `src/EthernaSdk.Credit.Common/GenClients/`. Then re-apply the Native AOT fixes of [doc/NativeAot.md](doc/NativeAot.md), and add any new request body or response type to the context of the `.Aot.cs` companion: the build fails until the first, and the probe smoke test catches the second.
- **Dry mode reaches both gateway clients.** `dryMode` on `AddEthernaGatewayClient` goes to the `SwarmClient` and to `EthernaUserGatewayClient`, which expose it as `IsDryMode`: their writes become no-ops, their reads go on. A new write of `EthernaUserGatewayClient` skips in dry mode the same way. A dry purchase answers a reference that `TryGetNewPostageBatchIdFromPostageRefAsync` resolves to `PostageBatchId.Zero` without asking the gateway, as the dry `SwarmClient` answers the zero batch. `GatewayService` is in the dry mode of its clients (`IsDryMode`), and refuses at construction two clients that disagree on it. It still skips by itself the batch purchase, which in dry mode has no batch to wait for, and the download funding and defunding, logging each skip.
- **A batch purchase is two waits.** `GatewayService.BuyPostageBatchAsync` first waits for the batch to be created, with the gateway only: the purchase answers with a reference, read until the gateway resolves it to the batch id. No batch id yet (`TryGetNewPostageBatchIdFromPostageRefAsync` returns `null` while the purchase is pending, or when the reference is unknown) and any error of the gateway count as "not created yet", except the `410` of a purchase the gateway gave up, which propagates. Then it waits for the batch to be usable, through SwarmSdk's `PostageBatchUsablePoller`: a read that misses its bound, a `404` and a `504` of the node count as "not usable yet". Both waits read every `BatchCheckTimeSpan`, are cancelled by the caller's token, throw `TimeoutException` when their timeout elapses (`BatchCreationTimeout`, `BatchUsableTimeout`), and measure time through the `TimeProvider` of the service, an optional constructor parameter that the tests replace to run without real delays.
- **Logging** uses strongly-typed `LoggerMessage.Define` delegates in each project's `Extensions/LoggerExtensions.cs` (internal), grouped by level and alphabetical within the group, with incremental never-reused event ids, per project; the header comment `Last event id is: N` is the source of truth for the next free id — update it when adding a delegate. Add an event there, never an inline `logger.LogX` call. A logger is an optional last constructor parameter (`ILogger<T>? logger = null`, replaced by `NullLogger` when missing): the container injects it into the services it builds, the `AddEtherna…Client` factories pass it to the clients they build with `new`, and a consumer building a type by hand gets no logs until it passes one — a required parameter would break those callers. `UFileProvider` shares its logger with the files it builds, so their events carry its category. Levels: Information for an action with an effect outside the process, or one that dry mode skipped (a postage batch purchase requested, created, usable); Debug for the steps of a wait and for what an operation produced (a batch not created or not usable yet, a manifest written or read, a file copied, an online request refused); Warning for a failure the code tolerates instead of throwing (a failed read of a batch reference, a video left out of the previews, a failed online or Swarm request). A failed read of the batch during the usable wait is Debug: the SwarmSdk poller decides whether to tolerate it, and it reaches the caller when it does not. What is thrown to the caller is not logged: the caller owns it. An online file uri is logged, and named in the messages of the exceptions, without its user info and query, which can carry credentials (`RemoveUriSecrets`). The REST calls are not logged by the SDK: the `HttpClient` factory already logs each request on its `System.Net.Http.HttpClient.<name>` categories.
- **This is a library: always `ConfigureAwait(false)`** on every await. This is the opposite of the Etherna ASP.NET Core service repos (beehive, credit, index, sso), where `ConfigureAwait` is omitted.
- **Public API surface is the product.** These packages are published to NuGet: keep the public surface intentional, document the client interfaces with XML docs, and remember both target frameworks must compile.
- **The license is GNU LGPL v3 or later**, stated by the `COPYING` + `COPYING.LESSER` text pair the GitHub detector reads as LGPL-3.0 (it recognises the lesser terms by that exact file name), and declared to the package registries by the `PackageLicenseExpression` of every packable `.csproj` — `LGPL-3.0-or-later`, the SPDX form of the source header wording, mutually exclusive with `PackageLicenseFile`, which no project sets (NuGet accepts a single license file anyway, and a file carries no machine readable identifier). Both texts are packed as package content.
- **Package icon**: every packable `.csproj` declares `PackageIcon` over the root `icon.png`, packed as content beside the license texts and the readme. It is the Etherna symbol (the eye/node, without lettering: these packages carry the company brand, having no product mark of their own), cyan `#00ABBF` on a transparent 256 px square canvas — the same file, byte for byte, that Etherna Authentication ships, so the two families show one icon. The file is derived from the vector symbol of the brand kit (`logo-symbol.svg`, https://info.etherna.io/brand-kit/): a change to the artwork regenerates it from there for both repositories, never by editing the derived file.
- **Readme images**: `README.md` is packed as the readme of every package, and nuget.org renders only images hosted on its allowed domains (`img.shields.io`, `raw.githubusercontent.com`...): relative paths and other hosts are dropped, with a warning shown to the package owners. Every image in the readme is an absolute URL on an allowed host; the LGPL logo is the copy in `doc/lgplv3-with-text-154x68.png`, referenced through `raw.githubusercontent.com` on `main`.

## Issue tracker

Bugs and features are tracked in Jira project **ESC** (https://etherna.atlassian.net/projects/ESC). Branch names follow `feature/ESC-<id>-<slug>` / `improve/ESC-<id>-<slug>` / `fix/ESC-<id>-<slug>` — match this when creating branches. `dev` is the integration branch, `main` is stable; stable releases are tagged `v<version>` (e.g. `v0.3.3`).

# Coding Style

## General Principles

- Keep commits clean: only include changes strictly necessary for the task at hand.
- Keep `README.md` aligned: when a change touches packages, features, or build steps, update `README.md` in the same change. Its badges and packages tables name every published package, and its code snippets are compiled against the `src/` projects before they are committed, since no build covers them.
- A security fix keeps its commit message and PR title neutral: the Jira key and what changes, never the vulnerability. The write-up stays in the Jira work item, hidden until the fixed version is released; outside reporters are directed to [SECURITY.md](SECURITY.md).
- Never reference AI agents or assistants in commits or code — no agent names, no `Co-Authored-By` agent trailers, no "generated/assisted by" notes. Commit messages and code must read as the team's own work.
- Exceptions to these conventions are accepted when strictly necessary or when they significantly improve code quality. Justify with a comment where needed.
- All elements (usings, properties, methods, fields, enum members, etc.) are always alphabetically ordered within their respective sections.
- Primary constructors are preferred everywhere the constructor is a simple parameter assignment.
- Keep code clean: remove unused variables, dead code, and redundant imports.
- Don't extract a private helper method for logic used in a single place — inline it. Reserve helpers for code shared by two or more call sites (or when extraction materially clarifies an otherwise long, complex method).
- Every source file starts with the standard LGPL-3.0 copyright header (`// Copyright 2020-present Etherna SA` … see any existing file). The Razor pages of the samples carry the same text in a `@* … *@` comment.

## Naming

- **Classes/Structs**: PascalCase (`EthernaUserSsoClient`, `VideoManifest`, `GatewayService`)
- **Interfaces**: `I` prefix (`IEthernaUserSsoClient`, `IGatewayService`, `IUFileProvider`)
- **Async methods**: always `Async` suffix (`GetPrivateUserInfoAsync`, `BuyPostageBatchAsync`)
- **Methods that may not act**: a method that can skip what its name says is a `Try*` returning `bool` (`TryAddEthernaUserDefaultApiScope`), never a silent return the caller can't see
- **Properties**: PascalCase (`Balance`, `AspectRatio`, `IsUnlimited`)
- **Private fields**: `_camelCase` only when backing a same-named property; otherwise plain `camelCase`
- **Primary constructor parameters**: `camelCase` without underscore
- **Constants**: PascalCase (`BzzDecimals`, `DetailsManifestFileName`, `BatchCheckTimeSpan`)
- **Enums**: PascalCase type and members (`ImageType.Avif`, `UUriKind.LocalAbsolute`)
- **Namespaces**: `Etherna.Sdk.<Module>.<Feature>` (e.g. `Etherna.Sdk.Users.Sso.Clients`)
- **Wrapper models**: public class, `internal` constructor taking the generated DTO
- **Generated clients**: `NSwagEtherna<Service>Client` in `GenClients/`, namespace `Etherna.Sdk.<Service>.GenClients`
- **Builder classes**: descriptive suffix (`EthernaUserClientsBuilder`, `EthernaInternalClientsBuilder`)

## Code Organization

- One class per file, filename matches class name
- Namespace mirrors folder structure exactly (under the `Etherna.Sdk` root namespace)
- Block-scoped namespaces: `namespace X { ... }` — NOT file-scoped
- Using directives at the top of the file, before the namespace block, always alphabetically ordered and kept to the minimum necessary
- No global usings — each file declares its own imports
- `// ReSharper disable CheckNamespace` when the declared namespace intentionally differs from the file path (the `EthernaUserClientsBuilderExtensions` files)

## Comments

Principal comments (generally multiline, important):
```csharp
// Capital start, ending period.
// Continued on next line if needed.
```

Secondary/separator comments:
```csharp
//no space, no capital, no ending period
```

## Member Ordering Within a Class

Use principal-style section comments (singular `// Constructor.` when there is only one):

```csharp
// Consts.
// Fields.
// Constructors.
// Static properties.
// Properties.
// Internal properties.
// Static methods.
// Methods.
// Internal methods.
// Protected methods.
// Helpers.
```

## Class Design

- `sealed` for concrete implementations not meant for inheritance (`public sealed class GatewayService`, `internal sealed class Manifest2DetailsDto`)
- `abstract` for base implementations (`VideoEncodingBase`, `VideoVariantBase`, `UUri`)
- `internal` constructors on wrapper models for controlled creation from generated DTOs
- Primary constructors everywhere the constructor is a simple assignment
- Adapter/wrapper pattern: wrap NSwag-generated clients behind clean interfaces
- Builder pattern for DI setup

## Async Patterns

- Always suffix with `Async`
- `CancellationToken cancellationToken = default` as the optional last parameter, always propagated to the generated client calls
- **Always use `ConfigureAwait(false)`** — this is a library:
  ```csharp
  public async Task<PrivateUserInfo> GetPrivateUserInfoAsync(CancellationToken cancellationToken = default) =>
      new(await generatedClient.IdentityAsync(cancellationToken).ConfigureAwait(false));
  ```
- Return `Task` or `Task<T>`, never `async void`

## Null Handling

- Nullable reference types enabled
- `ArgumentNullException.ThrowIfNull()` for parameter validation
- `is null` / `is not null` pattern matching
- Prefer `null` over `default` wherever the type admits it: optional parameter defaults, late-init member initializers (`= null!`, not `= default!`), returns and assignments. Keep `default` only where `null` can't apply: non-nullable value types (e.g. `CancellationToken cancellationToken = default`) and unconstrained generic type parameters.
- `??` and `??=` operators

## XML Documentation

Expected on the public client interfaces (`IEthernaUser*Client`, `IEthernaInternal*Client`); not compiler-enforced elsewhere:
```csharp
/// <summary>
/// Get current user private information.
/// </summary>
/// <param name="cancellationToken">A cancellation token.</param>
/// <returns>Current user private information</returns>
/// <exception cref="EthernaSsoApiException">A server side error occurred.</exception>
Task<PrivateUserInfo> GetPrivateUserInfoAsync(CancellationToken cancellationToken = default);
```

## Formatting

- Allman braces (opening brace on new line)
- 4-space indentation (2 spaces in `.csproj` files, per `.editorconfig`)
- Expression-bodied members for single-expression methods/properties
- LINQ method chains: one operation per line, aligned
- Blank line between member sections

## C# Language Features

- Pattern matching: `is`, `is not`, type patterns, property patterns
- Switch expressions
- Primary constructors everywhere applicable
- Collection expressions: `[]`, `[..spread]`
- Target-typed `new()` when type is clear
- Lock fields: prefer the dedicated `System.Threading.Lock` type (.NET 9+) over a plain `object` — more expressive, and the compiler enforces correct `lock` usage on it.
- Raw string literals for embedded data:
  ```csharp
  private const string UniswapV3Abi =
      """
      [{"inputs":[{"internalType":"address","name":"_factory","type":"address"}, ...
      """;
  ```

## LINQ

- Method syntax preferred
- Fluent chaining, one operation per line

## Dependency Injection

- Constructor injection exclusively
- Builder pattern with extension methods: `AddEthernaUserClients()` + per-service `AddEtherna<Service>Client()`, `AddEthernaInternalClients()`
- Factory-based registration for complex dependencies

## Testing (xUnit v3 + Moq)

- `[Fact]` for basic tests; `[Theory, MemberData(nameof(…))]` with test-element helper classes for parameterized cases (see `BasicUUriTest`)
- AAA pattern with section comments: `// Setup.`, `// Action.`, `// Assert.`
- Moq for mocking
- Test projects mirror the project under test (`EthernaSdk.Tools.Video.UnitTests` mirrors `EthernaSdk.Tools.Video`, same folder structure); add a new mirror test project only when a project grows logic that needs covering
