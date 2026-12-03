// Copyright 2020-present Etherna SA
// This file is part of Etherna SDK .Net.
// 
// Etherna SDK .Net is free software: you can redistribute it and/or modify it under the terms of the
// GNU Lesser General Public License as published by the Free Software Foundation,
// either version 3 of the License, or (at your option) any later version.
// 
// Etherna SDK .Net is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY;
// without even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.
// See the GNU Lesser General Public License for more details.
// 
// You should have received a copy of the GNU Lesser General Public License along with Etherna SDK .Net.
// If not, see <https://www.gnu.org/licenses/>.

using Etherna.Sdk.Tools.UniversalFiles;
using Etherna.Sdk.Tools.UniversalFiles.Extensions;
using Etherna.Sdk.Tools.Video.Models;
using Etherna.SwarmSdk;
using Etherna.SwarmSdk.Hashing;
using Etherna.SwarmSdk.Hashing.Postage;
using Etherna.SwarmSdk.Manifest;
using Etherna.SwarmSdk.Models;
using Etherna.SwarmSdk.Stores;
using M3U8Parser;
using Moq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Etherna.Sdk.Tools.Video.Services
{
    public sealed class HlsServiceTest : IDisposable
    {
        // Consts.
        private const string MasterPlaylistText =
            """
            #EXTM3U
            #EXT-X-VERSION:3
            #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720
            720p/playlist.m3u8
            #EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=640x360
            360p/playlist.m3u8
            """;
        private const string MediaPlaylistText =
            """
            #EXTM3U
            #EXT-X-VERSION:3
            #EXT-X-TARGETDURATION:10
            #EXTINF:9.009,
            segment0.ts
            #EXTINF:3.003,
            segment1.ts
            #EXT-X-ENDLIST
            """;

        // Classes.
        private sealed class StubHttpMessageHandler(IReadOnlyDictionary<string, string> files)
            : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken) =>
                Task.FromResult(files.TryGetValue(request.RequestUri!.ToString(), out var content) ?
                    new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content), RequestMessage = request } :
                    new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
        }

        // Fields.
        private readonly string directory = Directory.CreateTempSubdirectory("hls-service-test-").FullName;
        private readonly UFileProvider uFileProvider = new(new Mock<IHttpClientFactory>().Object);

        // Methods.
        public void Dispose() => Directory.Delete(directory, true);

        // Tests.
        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ReadsTheStreamsOfALocalMasterPlaylist()
        {
            // Setup.
            var hlsService = new HlsService(uFileProvider);
            var masterFile = await BuildPlaylistFileHelper("master.m3u8", MasterPlaylistText);
            foreach (var quality in new[] { "720p", "360p" })
            {
                Directory.CreateDirectory(Path.Combine(directory, quality));
                await BuildPlaylistFileHelper(Path.Combine(quality, "playlist.m3u8"), MediaPlaylistText);
                await File.WriteAllBytesAsync(
                    Path.Combine(directory, quality, "segment0.ts"),
                    new byte[100],
                    TestContext.Current.CancellationToken);
                await File.WriteAllBytesAsync(
                    Path.Combine(directory, quality, "segment1.ts"),
                    new byte[50],
                    TestContext.Current.CancellationToken);
            }

            // Action.
            var encoding = await hlsService.ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
                TimeSpan.FromSeconds(12),
                masterFile,
                null,
                MasterPlaylist.LoadFromText(MasterPlaylistText),
                new MemoryChunkStore());

            // Assert.
            Assert.Collection(
                encoding.Variants,
                variant => Assert.Equal((720, 1280, 2), (variant.Height, variant.Width, ((HlsVideoVariant)variant).HlsSegmentFiles.Count)),
                variant => Assert.Equal((360, 640, 2), (variant.Height, variant.Width, ((HlsVideoVariant)variant).HlsSegmentFiles.Count)));
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ResolvesTheUrisOfAnOnlineMasterPlaylist()
        {
            // Setup.
            const string masterPlaylistText =
                """
                #EXTM3U
                #EXT-X-VERSION:3
                #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720
                720p/playlist.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=640x360
                https://cdn.example.com/360p/playlist.m3u8
                """;
            var onlineUFileProvider = new UFileProvider(BuildHttpClientFactoryHelper(new Dictionary<string, string>
            {
                ["https://example.com/videos/master.m3u8"] = masterPlaylistText,
                ["https://example.com/videos/720p/playlist.m3u8"] = MediaPlaylistText,
                ["https://example.com/videos/720p/segment0.ts"] = "segment0",
                ["https://example.com/videos/720p/segment1.ts"] = "segment1",
                ["https://cdn.example.com/360p/playlist.m3u8"] = MediaPlaylistText,
                ["https://cdn.example.com/360p/segment0.ts"] = "segment0",
                ["https://cdn.example.com/360p/segment1.ts"] = "segment1"
            }));
            var hlsService = new HlsService(onlineUFileProvider);
            var masterFile = await FileBase.BuildFromUFileAsync(
                onlineUFileProvider.BuildNewUFile(new BasicUUri("https://example.com/videos/master.m3u8")));

            // Action.
            var encoding = await hlsService.ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
                TimeSpan.FromSeconds(12),
                masterFile,
                null,
                MasterPlaylist.LoadFromText(masterPlaylistText),
                new MemoryChunkStore());

            // Assert.
            Assert.Equal("https://example.com/videos/", encoding.EncodingDirectoryPath);
            Assert.Equal(
                [
                    new BasicUUri("https://example.com/videos/720p/playlist.m3u8", UUriKind.OnlineAbsolute),
                    new BasicUUri("https://example.com/videos/720p/segment0.ts", UUriKind.OnlineAbsolute),
                    new BasicUUri("https://example.com/videos/720p/segment1.ts", UUriKind.OnlineAbsolute),
                    new BasicUUri("https://cdn.example.com/360p/playlist.m3u8", UUriKind.OnlineAbsolute),
                    new BasicUUri("https://cdn.example.com/360p/segment0.ts", UUriKind.OnlineAbsolute),
                    new BasicUUri("https://cdn.example.com/360p/segment1.ts", UUriKind.OnlineAbsolute)
                ],
                GetVariantFilesHelper(encoding).Select(f => f.UUri));
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ResolvesTheUrisAndReferencesOfASwarmMasterPlaylist()
        {
            // Setup.
            var chunkStore = new MemoryChunkStore();
            (string Path, string Content, SwarmReference Reference)[] swarmFiles =
            [
                ("videos/master.m3u8", MasterPlaylistText, "0000000000000000000000000000000000000000000000000000000000000001"),
                ("videos/720p/playlist.m3u8", MediaPlaylistText, "0000000000000000000000000000000000000000000000000000000000000002"),
                ("videos/720p/segment0.ts", "segment0", "0000000000000000000000000000000000000000000000000000000000000003"),
                ("videos/720p/segment1.ts", "segment1", "0000000000000000000000000000000000000000000000000000000000000004"),
                ("videos/360p/playlist.m3u8", MediaPlaylistText, "0000000000000000000000000000000000000000000000000000000000000005"),
                ("videos/360p/segment0.ts", "segment0", "0000000000000000000000000000000000000000000000000000000000000006"),
                ("videos/360p/segment1.ts", "segment1", "0000000000000000000000000000000000000000000000000000000000000007")
            ];
            var rootReference = await UploadManifestHelper(chunkStore, swarmFiles.Select(f => (f.Path, f.Reference)));
            var swarmUFileProvider = new UFileProvider(new Mock<IHttpClientFactory>().Object)
                .UseSwarmUFiles(BuildSwarmClientHelper(chunkStore, swarmFiles.ToDictionary(f => f.Path, f => f.Content)));
            var hlsService = new HlsService(swarmUFileProvider);
            var masterAddress = new SwarmAddress(rootReference, "videos/master.m3u8");
            var masterFile = await FileBase.BuildFromUFileAsync(
                swarmUFileProvider.BuildNewUFile(new SwarmUUri(masterAddress)));

            // Action.
            var encoding = await hlsService.ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
                TimeSpan.FromSeconds(12),
                masterFile,
                masterAddress,
                MasterPlaylist.LoadFromText(MasterPlaylistText),
                chunkStore);

            // Assert.
            Assert.Equal($"{rootReference}/videos/", encoding.EncodingDirectoryPath);
            Assert.Equal(
                swarmFiles[1..].Select(f => (
                    (UUri)new SwarmUUri($"{rootReference}/{f.Path}", UUriKind.OnlineAbsolute),
                    (SwarmReference?)f.Reference)),
                GetVariantFilesHelper(encoding).Select(f => (f.UUri, f.SwarmReference)));
        }

        [Fact]
        public async Task TryParseHlsMasterPlaylistFromFileAsync_ParsesAMasterPlaylist()
        {
            // Setup.
            var hlsService = new HlsService(uFileProvider);
            var playlistFile = await BuildPlaylistFileHelper("master.m3u8", MasterPlaylistText);

            // Action.
            var masterPlaylist = await hlsService.TryParseHlsMasterPlaylistFromFileAsync(playlistFile);

            // Assert.
            Assert.NotNull(masterPlaylist);
            Assert.Equal(["720p/playlist.m3u8", "360p/playlist.m3u8"], masterPlaylist.Streams.ConvertAll(s => s.Uri));
        }

        [Fact]
        public async Task TryParseHlsMasterPlaylistFromFileAsync_ReturnsNullForAMediaPlaylist()
        {
            // Setup.
            var hlsService = new HlsService(uFileProvider);
            var playlistFile = await BuildPlaylistFileHelper("playlist.m3u8", MediaPlaylistText);

            // Action.
            var masterPlaylist = await hlsService.TryParseHlsMasterPlaylistFromFileAsync(playlistFile);

            // Assert.
            Assert.Null(masterPlaylist);
        }

        // Helpers.
        private static IHttpClientFactory BuildHttpClientFactoryHelper(IReadOnlyDictionary<string, string> files)
        {
            var httpClientFactoryMock = new Mock<IHttpClientFactory>();
            httpClientFactoryMock.Setup(f => f.CreateClient(It.IsAny<string>()))
                .Returns(() => new HttpClient(new StubHttpMessageHandler(files)));
            return httpClientFactoryMock.Object;
        }

        private async Task<FileBase> BuildPlaylistFileHelper(string fileName, string content)
        {
            var filePath = Path.Combine(directory, fileName);
            await File.WriteAllTextAsync(filePath, content);
            return await FileBase.BuildFromUFileAsync(
                uFileProvider.BuildNewUFile(new BasicUUri(filePath, UUriKind.LocalAbsolute)));
        }

        private static ISwarmClient BuildSwarmClientHelper(
            IReadOnlyChunkStore chunkStore,
            IReadOnlyDictionary<string, string> files)
        {
            byte[] GetContent(SwarmAddress address) =>
                Encoding.UTF8.GetBytes(files[address.Path.TrimStart(SwarmAddress.Separator)]);
            SwarmResponseHeaders GetHeaders(SwarmAddress address) =>
                new(new Dictionary<string, IEnumerable<string>>
                {
                    ["Content-Length"] = [GetContent(address).Length.ToString(CultureInfo.InvariantCulture)]
                });

            var swarmClientMock = new Mock<ISwarmClient>();
            swarmClientMock.Setup(c => c.GetChunkAsync(
                    It.IsAny<SwarmHash>(),
                    It.IsAny<SwarmChunkBmt>(),
                    It.IsAny<bool?>(),
                    It.IsAny<long?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Returns(new InvocationFunc(invocation =>
                    chunkStore.GetAsync((SwarmHash)invocation.Arguments[0]!)));
            swarmClientMock.Setup(c => c.GetFileAsync(
                    It.IsAny<SwarmAddress>(),
                    It.IsAny<bool?>(),
                    It.IsAny<RedundancyLevel?>(),
                    It.IsAny<RedundancyStrategy?>(),
                    It.IsAny<bool?>(),
                    It.IsAny<string?>(),
                    It.IsAny<int?>(),
                    It.IsAny<long?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Returns(new InvocationFunc(invocation =>
                {
                    var address = (SwarmAddress)invocation.Arguments[0]!;
                    return Task.FromResult(new FileResponse(GetHeaders(address), new MemoryStream(GetContent(address))));
                }));
            swarmClientMock.Setup(c => c.TryGetFileHeadersAsync(
                    It.IsAny<SwarmAddress>(),
                    It.IsAny<long?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<RedundancyLevel?>(),
                    It.IsAny<RedundancyStrategy?>(),
                    It.IsAny<bool?>(),
                    It.IsAny<bool?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Returns(new InvocationFunc(invocation =>
                    Task.FromResult<SwarmResponseHeaders?>(GetHeaders((SwarmAddress)invocation.Arguments[0]!))));
            return swarmClientMock.Object;
        }

        private static IEnumerable<FileBase> GetVariantFilesHelper(VideoEncodingBase encoding) =>
            encoding.Variants.Cast<HlsVideoVariant>().SelectMany(v => v.HlsSegmentFiles.Prepend(v.EntryFile));

        private static async Task<SwarmReference> UploadManifestHelper(
            IChunkStore chunkStore,
            IEnumerable<(string Path, SwarmReference Reference)> files)
        {
            var manifest = new WritableMantarayManifest(
                chunkStore,
                new FakePostageStamper(),
                RedundancyLevel.None,
                false,
                0,
                null);
            foreach (var (path, reference) in files)
                manifest.Add(path, ManifestEntry.NewFile(reference, new Dictionary<string, string>
                {
                    [ManifestEntry.FilenameKey] = path.Split(SwarmAddress.Separator)[^1]
                }));
            return await manifest.GetReferenceAsync(new Hasher());
        }
    }
}
