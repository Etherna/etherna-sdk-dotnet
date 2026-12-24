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
using Etherna.SwarmSdk.Services;
using Etherna.SwarmSdk.Stores;
using Moq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Etherna.Sdk.Tools.Video.Services
{
    public sealed class VideoMappingServiceTest : IDisposable
    {
        // Consts.
        private const string Blurhash = "LEHV6nWB2yk8pyo0adR*.7kCMdnj";
        private static readonly DateTimeOffset CreatedAt = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        private static readonly EthAddress OwnerAddress = "0x7cd4878e21d9ce3da6611ae27a1b73827af81374";

        // Fields.
        private readonly ChunkService chunkService = new();
        private readonly LocalDirectoryChunkStore chunkStore;
        private readonly string directory = Directory.CreateTempSubdirectory("video-mapping-service-test-").FullName;
        private readonly UFileProvider uFileProvider = new(new Mock<IHttpClientFactory>().Object);
        private readonly VideoManifestService videoManifestService;
        private readonly VideoMappingService videoMappingService;

        // Constructor.
        public VideoMappingServiceTest()
        {
            //a Swarm node that serves from a local directory the chunks written in it: the provider reads from it
            //the Swarm files, and the local ones as they are
            chunkStore = new LocalDirectoryChunkStore(Directory.CreateDirectory(Path.Combine(directory, "chunks")).FullName);
            uFileProvider.UseSwarmUFiles(BuildSwarmClientHelper());
            videoManifestService = new VideoManifestService(chunkService);
            videoMappingService = new VideoMappingService(new HlsService(uFileProvider), uFileProvider);
        }

        // Methods.
        public void Dispose() => Directory.Delete(directory, true);

        // Tests.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task BuildVideoAsync_GivesAVideoThatBuildsTheSameManifest(bool isHls)
        {
            // Setup.
            var (manifest, publishedManifest) = await PublishVideoHelper(isHls);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(
                publishedManifest,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            //every file is found again with its reference, at the same path: publishing the video again changes
            //nothing of the manifest, and writes no file
            Assert.Equal(manifest, videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt, "personal data"));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task BuildVideoAsync_RebuildsAContentOfAudioAloneThatBuildsTheSameManifest(bool fromMasterPlaylist)
        {
            // Setup.
            var (manifest, publishedManifest) = await PublishAudioOnlyContentHelper(fromMasterPlaylist);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(
                publishedManifest,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            //the manifest is read back valid, and tells a content of audio alone
            Assert.Empty(publishedManifest.ValidationErrors);
            Assert.True(publishedManifest.Manifest!.IsAudioOnly);

            //the content is rebuilt with no video: its variant with the audio alone, with its codecs and its files,
            //each with the reference it was published with
            Assert.True(video.IsAudioOnly);
            Assert.Null(video.AspectRatio);
            Assert.Equal(TimeSpan.FromSeconds(12), video.Duration);
            var encoding = Assert.IsType<HlsVideoEncoding>(video.VideoEncoding);
            Assert.Empty(encoding.Variants);
            var audioVariant = Assert.Single(encoding.AudioVariants);
            Assert.Equal("mp4a.40.2", audioVariant.Codecs);
            Assert.Equal(
                ["playlist.m3u8", "playlist.m4s"],
                audioVariant.MediaFiles.Prepend(audioVariant.PlaylistFile).Select(f => f.FileName));
            Assert.Equal(
                manifest.VideoSources.Single().Metadata.AdditionalFiles.Select(f => (SwarmReference?)f.File.SwarmReference),
                encoding.PlaylistFiles.Concat(encoding.MediaFiles).Select(f => f.SwarmReference));

            //and so the manifest is the same again: publishing the content again writes no file
            Assert.Equal(manifest, videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt, "personal data"));
        }

        [Fact]
        public async Task BuildVideoAsync_RebuildsAnFmp4HlsEncodingWithTheInitializationSectionsOfItsStreams()
        {
            // Setup.
            var (manifest, publishedManifest) = await PublishFmp4VideoHelper(false);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(
                publishedManifest,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            var encoding = Assert.IsType<HlsVideoEncoding>(video.VideoEncoding);
            Assert.Equal([(720, 1280), (360, 640), (360, 640)], encoding.Variants.Select(v => (v.Height, v.Width)));

            //each stream has its initialization section among its files, before its segments, with the reference
            //it was published with
            var files = encoding.Variants.Cast<HlsVideoVariant>()
                .SelectMany(v => v.MediaFiles.Prepend(v.EntryFile))
                .ToArray();
            Assert.Equal(
                [
                    "playlist.m3u8", "init_0.mp4", "0.m4s", "1.m4s",
                    "playlist.m3u8", "init_1.mp4", "0.m4s", "1.m4s",
                    "playlist.m3u8", "init_2.mp4", "0.m4s"
                ],
                files.Select(f => f.FileName));
            Assert.Equal(
                manifest.VideoSources.Single().Metadata.AdditionalFiles.Select(f => (SwarmReference?)f.File.SwarmReference),
                encoding.PlaylistFiles.Concat(encoding.MediaFiles).Select(f => f.SwarmReference));

            //and so the sizes, the paths and the files of the manifest are the same again
            Assert.Equal(manifest, videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt, "personal data"));
        }

        [Fact]
        public async Task BuildVideoAsync_KeepsTheDurationOfTheManifest()
        {
            // Setup.
            //the playlists last 12 seconds
            var (manifest, publishedManifest) = await PublishVideoHelper(isHls: true, duration: TimeSpan.FromSeconds(13));

            // Action.
            var video = await videoMappingService.BuildVideoAsync(
                publishedManifest,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal(manifest.Duration, video.Duration);
        }

        [Fact]
        public async Task BuildVideoAsync_RebuildsAnHlsEncodingFromItsMasterPlaylist()
        {
            // Setup.
            var (manifest, publishedManifest) = await PublishVideoHelper(isHls: true);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(
                publishedManifest,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            var encoding = Assert.IsType<HlsVideoEncoding>(video.VideoEncoding);
            Assert.Equal(TimeSpan.FromSeconds(12), encoding.Duration);
            Assert.Equal($"{publishedManifest.Reference}/sources/hls/", encoding.EncodingDirectoryPath);
            Assert.NotNull(encoding.MasterFile);
            Assert.Equal("master.m3u8", encoding.MasterFile.FileName);
            Assert.Equal([(720, 1280), (360, 640)], encoding.Variants.Select(v => (v.Height, v.Width)));

            //the files are the ones of the manifest, with their references, and they stay on Swarm
            var files = encoding.PlaylistFiles.Concat(encoding.MediaFiles)
                .Prepend(encoding.MasterFile)
                .ToArray();
            Assert.Equal(
                manifest.VideoSources.SelectMany(s =>
                    s.Metadata.AdditionalFiles.Select(f => (SwarmReference?)f.File.SwarmReference)
                        .Prepend(s.Metadata.ContentSwarmReference)),
                files.Select(f => f.SwarmReference));
            Assert.All(files, f => Assert.IsType<SwarmUUri>(f.UUri));
        }

        [Fact]
        public async Task BuildVideoAsync_RebuildsAnHlsEncodingFromTheMasterPlaylistOfAManifest2()
        {
            // Setup.
            var (manifest, publishedManifest) = await PublishFmp4VideoHelper(true, asManifest2: true);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(
                publishedManifest,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            //a 2.x manifest lists the playlists of the streams and of the audio rendition after the master one, which
            //is the only source without a size
            Assert.Equal(new Version(2, 1), publishedManifest.SchemaVersion);
            Assert.Equal(5, publishedManifest.Manifest!.VideoSources.Count());

            //the video rebuilt from it is the one published, with every file it leads to
            Assert.Equal(manifest, videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt, "personal data"));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task BuildVideoAsync_RebuildsEveryPlaylistOfAnHlsEncoding(bool asManifest2)
        {
            // Setup.
            var (manifest, publishedManifest) = await PublishHlsVideoWithEveryPlaylistHelper(asManifest2);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(
                publishedManifest,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            //the second stream declares no resolution: it is the variant that the manifest lists, with the height of
            //its quality and the width that the aspect ratio of the manifest gives
            var encoding = Assert.IsType<HlsVideoEncoding>(video.VideoEncoding);
            Assert.Equal(
                [("720p", 720, 1280), ("360p", 360, 640)],
                encoding.Variants.Select(v => (GetStreamNameHelper(v.EntryFile), v.Height, v.Width)));

            //the last stream declares nothing, and the manifest doesn't list it as a variant: it has the audio alone,
            //as the one that tells it with its codecs
            Assert.Equal(
                [("en", "mp4a.40.2"), ("low", null)],
                encoding.AudioVariants.Select(v => (GetStreamNameHelper(v.PlaylistFile), v.Codecs)));
            Assert.Equal(
                [
                    (HlsRenditionType.Audio, "English", "en", "en"),
                    (HlsRenditionType.Audio, "Italiano", "it", "it"),
                    (HlsRenditionType.Subtitles, "English", "en", "subs")
                ],
                encoding.Renditions.Select(r => (r.Type, r.Name!, r.Language!, GetStreamNameHelper(r.PlaylistFile))));
            Assert.Equal(
                ["iframes.m3u8"],
                encoding.IFramePlaylists.Select(p => p.PlaylistFile.FileName));

            //and so the manifest is the same again, with every file
            Assert.Equal(manifest, videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt, "personal data"));
        }

        [Fact]
        public async Task BuildVideoAsync_RefusesAStreamWithAVideoThatTheManifestDoesNotTell()
        {
            // Setup.
            //a manifest written without the variant of the stream that declares no resolution
            var (manifest, publishedManifest) = await PublishHlsVideoWithEveryPlaylistHelper();
            var (masterUri, masterSource) = manifest.VideoSources.Single();
            var alteredManifest = VideoManifest.BuildManifestV3(
                manifest.AspectRatio,
                manifest.CreatedAt,
                manifest.Description,
                manifest.Duration,
                manifest.IsNsfw,
                manifest.Title,
                manifest.OwnerEthAddress,
                null,
                [
                    new VideoManifestVideoSource(
                        masterSource.SourceRelativePath,
                        VideoType.Hls,
                        null,
                        masterSource.TotalSourceSize,
                        masterSource.Variants.Select(v => v.Variant).Where(v => v.Quality != "360p").ToArray(),
                        masterSource.AudioStreams.Select(a => a.AudioStream).ToArray(),
                        masterSource.AdditionalFiles.Select(f => f.File).ToArray(),
                        masterSource.ContentSwarmReference)
                ],
                manifest.Thumbnail!,
                manifest.CaptionSources.Select(c => c.Source).ToArray());

            // Action.
            var video = await videoMappingService.BuildVideoAsync(
                new PublishedVideoManifest(publishedManifest.Reference, alteredManifest, [], publishedManifest.SchemaVersion),
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            //what a manifest doesn't list as a variant has the audio alone
            var encoding = Assert.IsType<HlsVideoEncoding>(video.VideoEncoding);
            Assert.Equal(["720p"], encoding.Variants.Select(v => GetStreamNameHelper(v.EntryFile)));
            Assert.Equal(["360p", "en", "low"], encoding.AudioVariants.Select(v => GetStreamNameHelper(v.PlaylistFile)));
        }

        [Fact]
        public async Task BuildVideoAsync_RebuildsAnMp4Encoding()
        {
            // Setup.
            var (manifest, publishedManifest) = await PublishVideoHelper(isHls: false);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(
                publishedManifest,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            var encoding = Assert.IsType<Mp4VideoEncoding>(video.VideoEncoding);
            Assert.Equal(TimeSpan.FromSeconds(12), encoding.Duration);
            Assert.Equal($"{publishedManifest.Reference}/sources/mp4/", encoding.EncodingDirectoryPath);
            Assert.Equal(
                [(720, 1280, "720.mp4"), (360, 640, "360.mp4")],
                encoding.Variants.Select(v => (v.Height, v.Width, v.EntryFile.FileName)));
            Assert.Equal(
                manifest.VideoSources.Select(s => (s.Metadata.ContentSwarmReference, s.Metadata.TotalSourceSize)),
                encoding.Variants.Select(v => (v.EntryFile.SwarmReference, v.TotalByteSize)));
        }

        [Fact]
        public async Task BuildVideoAsync_RebuildsAnMp4EncodingWithTheAspectRatioOfTheManifest()
        {
            // Setup.
            //a resolution whose ratio, as the manifest stores it, gives back a width just below the real one
            var (manifest, publishedManifest) = await PublishVideoHelper(isHls: false, [(240, 500)]);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(
                publishedManifest,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal(manifest.AspectRatio, video.AspectRatio);
            Assert.Equal((240, 500), Assert.Single(video.VideoEncoding.Variants.Select(v => (v.Height, v.Width))));
        }

        [Fact]
        public async Task BuildVideoAsync_RebuildsTheAudioRenditionOfAnHlsEncoding()
        {
            // Setup.
            var (manifest, publishedManifest) = await PublishFmp4VideoHelper(true);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(
                publishedManifest,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            //the audio rendition is read again from the master playlist, with its files and the references they were
            //published with
            var encoding = Assert.IsType<HlsVideoEncoding>(video.VideoEncoding);
            var audioRendition = Assert.Single(encoding.Renditions);
            var files = audioRendition.MediaFiles.Prepend(audioRendition.PlaylistFile).ToArray();
            Assert.Equal(["playlist.m3u8", "init_3.mp4", "0.m4s", "1.m4s"], files.Select(f => f.FileName));
            Assert.Equal(
                manifest.VideoSources.Single().Metadata.AdditionalFiles
                    .Where(f => f.Uri.ToString().StartsWith("sources/hls/audio/", StringComparison.Ordinal))
                    .Select(f => (SwarmReference?)f.File.SwarmReference),
                files.Select(f => f.SwarmReference));
            Assert.All(
                encoding.Variants.Cast<HlsVideoVariant>(),
                variant => Assert.Same(audioRendition, variant.AudioRendition));

            //and so the manifest is the same again, with the files of the audio rendition
            Assert.Equal(manifest, videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt, "personal data"));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task BuildVideoAsync_RebuildsTheNsfwMarkerOfTheVideo(bool isNsfw)
        {
            // Setup.
            var (_, publishedManifest) = await PublishVideoHelper(isHls: true, isNsfw: isNsfw);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(
                publishedManifest,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal(isNsfw, video.IsNsfw);
        }

        [Fact]
        public async Task BuildVideoAsync_RebuildsTheSubtitles()
        {
            // Setup.
            var (manifest, publishedManifest) = await PublishVideoHelper(isHls: true);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(
                publishedManifest,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            var subtitle = Assert.Single(video.SubtitleFiles);
            Assert.Equal("en.vtt", subtitle.FileName);
            Assert.Equal("English", subtitle.Label);
            Assert.Equal("en", subtitle.LanguageCode);
            Assert.Equal(manifest.CaptionSources.Single().Source.ContentSwarmReference, subtitle.SwarmReference);
            Assert.IsType<SwarmUUri>(subtitle.UUri);
        }

        [Fact]
        public async Task BuildVideoAsync_RebuildsTheTextsOfTheVideo()
        {
            // Setup.
            var (_, publishedManifest) = await PublishVideoHelper(isHls: true);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(
                publishedManifest,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal("Description", video.Description);
            Assert.Equal(TimeSpan.FromSeconds(12), video.Duration);
            Assert.Equal("Title", video.Title);
        }

        [Fact]
        public async Task BuildVideoAsync_RebuildsTheThumbnailsFromTheDataOfTheManifest()
        {
            // Setup.
            var (manifest, publishedManifest) = await PublishVideoHelper(isHls: true);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(
                publishedManifest,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            //no image is decoded: the blurhash is the one of the manifest, and the heights come from its aspect ratio
            Assert.Equal(
                [("480.jpg", 480, 360, Blurhash, ImageType.Jpeg), ("960.jpg", 960, 720, Blurhash, ImageType.Jpeg)],
                video.ThumbnailFiles.Select(t => (t.FileName, t.Width, t.Height, t.Blurhash, t.ImageType)));
            Assert.Equal(
                manifest.Thumbnail!.Sources.Select(s => s.Metadata.ContentSwarmReference),
                video.ThumbnailFiles.Select(t => t.SwarmReference));
            Assert.All(video.ThumbnailFiles, t => Assert.IsType<SwarmUUri>(t.UUri));
        }

        [Fact]
        public async Task BuildVideoAsync_ThrowsWithAManifestOfAnotherSchemaVersion()
        {
            // Setup.
            var publishedManifest = new PublishedVideoManifest(
                BuildReferenceHelper(1),
                BuildManifestHelper([VideoType.Mp4]),
                [],
                new Version(1, 0));

            // Assert.
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => videoMappingService.BuildVideoAsync(publishedManifest, chunkStore, TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task BuildVideoAsync_ThrowsWithAManifestThatIsNotValid()
        {
            // Setup.
            var publishedManifest = new PublishedVideoManifest(
                BuildReferenceHelper(1),
                null,
                [new ValidationError(ValidationErrorType.Unknown, "not valid")],
                new Version(2, 1));

            // Assert.
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => videoMappingService.BuildVideoAsync(publishedManifest, chunkStore, TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task BuildVideoAsync_ThrowsWithoutThumbnail()
        {
            // Setup.
            var publishedManifest = new PublishedVideoManifest(
                BuildReferenceHelper(1),
                BuildManifestHelper([VideoType.Mp4], withThumbnail: false),
                [],
                new Version(2, 1));

            // Assert.
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => videoMappingService.BuildVideoAsync(publishedManifest, chunkStore, TestContext.Current.CancellationToken));
        }

        [Theory]
        [InlineData(new[] { VideoType.Dash })]
        [InlineData(new[] { VideoType.Hls, VideoType.Mp4 })]
        public async Task BuildVideoAsync_ThrowsWithSourcesThatAreNotASingleHlsOrMp4Encoding(VideoType[] videoSourceTypes)
        {
            // Setup.
            var publishedManifest = new PublishedVideoManifest(
                BuildReferenceHelper(1),
                BuildManifestHelper(videoSourceTypes),
                [],
                new Version(2, 1));

            // Assert.
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => videoMappingService.BuildVideoAsync(publishedManifest, chunkStore, TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task BuildVideoManifest_GivesAManifestWhoseMantarayListsEveryFileOfTheVideo()
        {
            // Action.
            var (_, publishedManifest) = await PublishFmp4VideoHelper(true);

            // Assert.
            //each file at its path, with its content type and its name, as a 2.x manifest listed them: the preview and
            //the details, every file of the encoding, the thumbnails and the captions
            Assert.Equal(
                [
                    ("captions/en.vtt", "text/vtt", "en.vtt"),
                    ("details", "application/json", "details"),
                    ("preview", "application/json", "preview"),
                    ("sources/hls/360p-avc1/0.m4s", "video/iso.segment", "0.m4s"),
                    ("sources/hls/360p-avc1/init_2.mp4", "video/mp4", "init_2.mp4"),
                    ("sources/hls/360p-avc1/playlist.m3u8", "application/x-mpegURL", "playlist.m3u8"),
                    ("sources/hls/360p/0.m4s", "video/iso.segment", "0.m4s"),
                    ("sources/hls/360p/1.m4s", "video/iso.segment", "1.m4s"),
                    ("sources/hls/360p/init_1.mp4", "video/mp4", "init_1.mp4"),
                    ("sources/hls/360p/playlist.m3u8", "application/x-mpegURL", "playlist.m3u8"),
                    ("sources/hls/720p/0.m4s", "video/iso.segment", "0.m4s"),
                    ("sources/hls/720p/1.m4s", "video/iso.segment", "1.m4s"),
                    ("sources/hls/720p/init_0.mp4", "video/mp4", "init_0.mp4"),
                    ("sources/hls/720p/playlist.m3u8", "application/x-mpegURL", "playlist.m3u8"),
                    ("sources/hls/audio/0.m4s", "video/iso.segment", "0.m4s"),
                    ("sources/hls/audio/1.m4s", "video/iso.segment", "1.m4s"),
                    ("sources/hls/audio/init_3.mp4", "video/mp4", "init_3.mp4"),
                    ("sources/hls/audio/playlist.m3u8", "application/x-mpegURL", "playlist.m3u8"),
                    ("sources/hls/master.m3u8", "application/x-mpegURL", "master.m3u8"),
                    ("thumb/480.jpg", "image/jpeg", "480.jpg"),
                    ("thumb/960.jpg", "image/jpeg", "960.jpg")
                ],
                await ListMantarayFilesHelper(publishedManifest.Reference));
        }

        [Fact]
        public async Task BuildVideoManifest_GivesAnHlsEncodingItsMasterPlaylistAsOnlySource()
        {
            // Setup.
            var video = await BuildVideoHelper(await BuildHlsVideoEncodingHelper());

            // Action.
            var manifest = videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt);

            // Assert.
            //the master playlist lists the streams: it is the only source, with the size of the whole encoding, and
            //it lists each variant with its quality, its codecs, when the encoding knows them, and the bytes of its
            //files, the weight of a whole view at that quality. The playlists of the streams, and then their segments,
            //are its additional files. Every path is relative to the directory of the encoding, with '/' on every system
            Assert.Equal(
                [
                    (new SwarmUri("sources/hls/master.m3u8", UriKind.Relative),
                        new VideoManifestVideoSource(
                            "master.m3u8",
                            VideoType.Hls,
                            null,
                            10 + 2 * (10 + 100 + 50),
                            [
                                new VideoManifestVideoSourceVariant("720p/playlist.m3u8", "720p", "avc1.64001f,mp4a.40.2", 10 + 100 + 50),
                                new VideoManifestVideoSourceVariant("360p/playlist.m3u8", "360p", null, 10 + 100 + 50)
                            ],
                            [],
                            [
                                new VideoManifestVideoSourceAdditionalFile("720p/playlist.m3u8", BuildReferenceHelper(2), true),
                                new VideoManifestVideoSourceAdditionalFile("360p/playlist.m3u8", BuildReferenceHelper(5), true),
                                new VideoManifestVideoSourceAdditionalFile("720p/0.ts", BuildReferenceHelper(3), false),
                                new VideoManifestVideoSourceAdditionalFile("720p/1.ts", BuildReferenceHelper(4), false),
                                new VideoManifestVideoSourceAdditionalFile("360p/0.ts", BuildReferenceHelper(6), false),
                                new VideoManifestVideoSourceAdditionalFile("360p/1.ts", BuildReferenceHelper(7), false)
                            ],
                            BuildReferenceHelper(1)))
                ],
                manifest.VideoSources);
        }

        [Fact]
        public async Task BuildVideoManifest_ListsTheFilesOfTheStreamsAndOfTheAudioRenditionAsAdditionalFiles()
        {
            // Action.
            var (manifest, publishedManifest) = await PublishFmp4VideoHelper(true);

            // Assert.
            //the master playlist is the only source, with the size of the whole encoding
            var encodingByteSize = new DirectoryInfo(Path.Combine(directory, "source", "video"))
                .GetFiles("*", SearchOption.AllDirectories)
                .Sum(f => f.Length);
            var expectedSource = (new SwarmUri("sources/hls/master.m3u8", UriKind.Relative), (string?)null, encodingByteSize);
            Assert.Equal(
                expectedSource,
                Assert.Single(manifest.VideoSources.Select(s => (s.Uri, s.Metadata.Quality, s.Metadata.TotalSourceSize))));

            //the playlists of the streams and of the audio rendition, then the initialization section and the segments
            //of each, are its additional files, for the mantaray manifest, with their content type
            Assert.Equal(
                [
                    (new SwarmUri("sources/hls/720p/playlist.m3u8", UriKind.Relative), "application/x-mpegURL"),
                    (new SwarmUri("sources/hls/360p/playlist.m3u8", UriKind.Relative), "application/x-mpegURL"),
                    (new SwarmUri("sources/hls/360p-avc1/playlist.m3u8", UriKind.Relative), "application/x-mpegURL"),
                    (new SwarmUri("sources/hls/audio/playlist.m3u8", UriKind.Relative), "application/x-mpegURL"),
                    (new SwarmUri("sources/hls/720p/init_0.mp4", UriKind.Relative), "video/mp4"),
                    (new SwarmUri("sources/hls/720p/0.m4s", UriKind.Relative), "video/iso.segment"),
                    (new SwarmUri("sources/hls/720p/1.m4s", UriKind.Relative), "video/iso.segment"),
                    (new SwarmUri("sources/hls/360p/init_1.mp4", UriKind.Relative), "video/mp4"),
                    (new SwarmUri("sources/hls/360p/0.m4s", UriKind.Relative), "video/iso.segment"),
                    (new SwarmUri("sources/hls/360p/1.m4s", UriKind.Relative), "video/iso.segment"),
                    (new SwarmUri("sources/hls/360p-avc1/init_2.mp4", UriKind.Relative), "video/mp4"),
                    (new SwarmUri("sources/hls/360p-avc1/0.m4s", UriKind.Relative), "video/iso.segment"),
                    (new SwarmUri("sources/hls/audio/init_3.mp4", UriKind.Relative), "video/mp4"),
                    (new SwarmUri("sources/hls/audio/0.m4s", UriKind.Relative), "video/iso.segment"),
                    (new SwarmUri("sources/hls/audio/1.m4s", UriKind.Relative), "video/iso.segment")
                ],
                manifest.VideoSources.Single().Metadata.AdditionalFiles.Select(f => (f.Uri, f.File.MimeContentType)));

            //the manifest is published as a 3.0, and read back valid with the same source
            Assert.Empty(publishedManifest.ValidationErrors);
            Assert.Equal(new Version(3, 0), publishedManifest.SchemaVersion);
            Assert.Equal(
                expectedSource,
                Assert.Single(publishedManifest.Manifest!.VideoSources.Select(s => (s.Uri, s.Metadata.Quality, s.Metadata.TotalSourceSize))));
        }

        [Fact]
        public async Task BuildVideoManifest_ListsEveryPlaylistOfAnHlsEncodingOnce()
        {
            // Action.
            var (manifest, publishedManifest) = await PublishHlsVideoWithEveryPlaylistHelper();

            // Assert.
            //the source has the size of the files of the encoding, each counted once
            var (_, source) = Assert.Single(manifest.VideoSources);
            var encodingDirectory = new DirectoryInfo(Path.Combine(directory, "source", "video"));
            Assert.Equal(
                encodingDirectory.GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length),
                source.TotalSourceSize);

            //it tells the variants of the video, and the playlists with the audio alone, each once: the ones of the
            //audio renditions, and then the ones of the streams with the audio alone. The master playlist declares
            //the codecs of a stream, and not the ones of a rendition: the english audio, a rendition that a stream
            //with the audio alone lists too, has the ones of that stream
            Assert.Equal(
                [
                    (new SwarmUri("sources/hls/720p/playlist.m3u8", UriKind.Relative), "720p", "avc1.64001f,mp4a.40.2"),
                    (new SwarmUri("sources/hls/360p/playlist.m3u8", UriKind.Relative), "360p", null)
                ],
                source.Variants.Select(v => (v.Uri, v.Variant.Quality, v.Variant.Codecs)));
            (string Name, string? Codecs)[] expectedAudioStreams = [("en", "mp4a.40.2"), ("it", null), ("low", null)];
            Assert.Equal(
                expectedAudioStreams.Select(stream => (
                    new SwarmUri($"sources/hls/{stream.Name}/playlist.m3u8", UriKind.Relative),
                    stream.Codecs,
                    encodingDirectory.GetDirectories(stream.Name).Single().GetFiles().Sum(f => f.Length))),
                source.AudioStreams.Select(a => (a.Uri, a.AudioStream.Codecs, a.AudioStream.TotalSourceSize)));

            //every playlist, also the ones that the manifest doesn't tell, and then every file they list, are its
            //additional files, each once and with its content type
            Assert.Equal(
                [
                    (new SwarmUri("sources/hls/720p/playlist.m3u8", UriKind.Relative), "application/x-mpegURL"),
                    (new SwarmUri("sources/hls/360p/playlist.m3u8", UriKind.Relative), "application/x-mpegURL"),
                    (new SwarmUri("sources/hls/en/playlist.m3u8", UriKind.Relative), "application/x-mpegURL"),
                    (new SwarmUri("sources/hls/low/playlist.m3u8", UriKind.Relative), "application/x-mpegURL"),
                    (new SwarmUri("sources/hls/it/playlist.m3u8", UriKind.Relative), "application/x-mpegURL"),
                    (new SwarmUri("sources/hls/subs/playlist.m3u8", UriKind.Relative), "application/x-mpegURL"),
                    (new SwarmUri("sources/hls/720p/iframes.m3u8", UriKind.Relative), "application/x-mpegURL"),
                    (new SwarmUri("sources/hls/720p/0.ts", UriKind.Relative), "video/MP2T"),
                    (new SwarmUri("sources/hls/360p/0.ts", UriKind.Relative), "video/MP2T"),
                    (new SwarmUri("sources/hls/en/0.aac", UriKind.Relative), "audio/aac"),
                    (new SwarmUri("sources/hls/low/0.aac", UriKind.Relative), "audio/aac"),
                    (new SwarmUri("sources/hls/it/0.aac", UriKind.Relative), "audio/aac"),
                    (new SwarmUri("sources/hls/subs/0.vtt", UriKind.Relative), "text/vtt")
                ],
                source.AdditionalFiles.Select(f => (f.Uri, f.File.MimeContentType)));

            //the manifest is published valid, with every file of the directory of the encoding at its path
            Assert.Empty(publishedManifest.ValidationErrors);
            Assert.Equal(
                encodingDirectory.GetFiles("*", SearchOption.AllDirectories)
                    .Select(f => "sources/hls/" + Path.GetRelativePath(encodingDirectory.FullName, f.FullName).Replace(Path.DirectorySeparatorChar, '/'))
                    .Order(StringComparer.Ordinal),
                (await ListMantarayFilesHelper(publishedManifest.Reference))
                    .Select(f => f.Path)
                    .Where(path => path.StartsWith("sources/", StringComparison.Ordinal)));
        }

        [Fact]
        public async Task BuildVideoManifest_PublishesAnHlsEncodingWhateverTheNamesOfItsFiles()
        {
            // Setup.
            //playlists without the extension of a playlist, packed audio segments, and segments whose name tells no format
            var audioRendition = new HlsRendition(
                await PublishSourceFileHelper(
                    Path.Combine("video", "audio", "list"),
                    "#EXTM3U\n#EXT-X-TARGETDURATION:6\n#EXTINF:6.0,\n0.aac\n#EXT-X-ENDLIST\n"),
                [await PublishSourceFileHelper(Path.Combine("video", "audio", "0.aac"), "segment 0 of the audio")],
                HlsRenditionType.Audio,
                "audio",
                null);
            var videoEncoding = new HlsVideoEncoding(
                TimeSpan.FromSeconds(12),
                Path.Combine(directory, "source", "video"),
                await PublishSourceFileHelper(
                    Path.Combine("video", "main"),
                    "#EXTM3U\n#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"aac\",NAME=\"audio\",DEFAULT=YES,URI=\"audio/list\"\n" +
                    "#EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=1280x720,AUDIO=\"aac\"\n720p/list\n"),
                [
                    new HlsVideoVariant(
                        await PublishSourceFileHelper(
                            Path.Combine("video", "720p", "list"),
                            "#EXTM3U\n#EXT-X-TARGETDURATION:6\n#EXTINF:6.0,\n0\n#EXTINF:6.0,\n1.mkv\n#EXT-X-ENDLIST\n"),
                        [
                            await PublishSourceFileHelper(Path.Combine("video", "720p", "0"), "segment 0 of 720p"),
                            await PublishSourceFileHelper(Path.Combine("video", "720p", "1.mkv"), "segment 1 of 720p")
                        ],
                        720,
                        1280,
                        null,
                        audioRendition)
                ],
                [],
                [audioRendition],
                []);

            // Action.
            var (manifest, publishedManifest) = await PublishEncodingHelper(videoEncoding);
            var video = await videoMappingService.BuildVideoAsync(
                publishedManifest,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            //a playlist is served as one by what lists it, the other files by the format that their name tells
            Assert.Equal(
                [
                    ("sources/hls/720p/0", "application/octet-stream", "0"),
                    ("sources/hls/720p/1.mkv", "application/octet-stream", "1.mkv"),
                    ("sources/hls/720p/list", "application/x-mpegURL", "list"),
                    ("sources/hls/audio/0.aac", "audio/aac", "0.aac"),
                    ("sources/hls/audio/list", "application/x-mpegURL", "list"),
                    ("sources/hls/main", "application/x-mpegURL", "main")
                ],
                (await ListMantarayFilesHelper(publishedManifest.Reference))
                    .Where(f => f.Path.StartsWith("sources/hls/", StringComparison.Ordinal)));

            //and the video rebuilt from the manifest is published with the same one
            Assert.Equal(manifest, videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt, "personal data"));
        }

        [Fact]
        public async Task BuildVideoManifest_ListsTheVariantsAndTheAudioRenditionOfAnHlsEncodingWithTheirSizes()
        {
            // Action.
            var (manifest, publishedManifest) = await PublishFmp4VideoHelper(true);

            // Assert.
            //the Hls source lists each variant of the master playlist with its quality, its codecs and the bytes of its
            //files, and the audio rendition with the bytes of its files: a whole view at a quality weighs its variant
            //and the audio rendition, and a reader knows it without reading a playlist. The two variants of the same
            //height are told apart by their codecs
            var sizes = new[] { "720p", "360p", "360p-avc1", "audio" }.ToDictionary(
                streamDirectory => streamDirectory,
                streamDirectory => new DirectoryInfo(Path.Combine(directory, "source", "video", streamDirectory))
                    .GetFiles()
                    .Sum(f => f.Length));
            (SwarmUri, string, string?, long)[] expectedVariants =
            [
                (new SwarmUri("sources/hls/720p/playlist.m3u8", UriKind.Relative), "720p", "av01.0.05M.08,mp4a.40.2", sizes["720p"]),
                (new SwarmUri("sources/hls/360p/playlist.m3u8", UriKind.Relative), "360p", "av01.0.01M.08,mp4a.40.2", sizes["360p"]),
                (new SwarmUri("sources/hls/360p-avc1/playlist.m3u8", UriKind.Relative), "360p", "avc1.64001e,mp4a.40.2", sizes["360p-avc1"])
            ];
            (SwarmUri, long)[] expectedAudioRenditions =
                [(new SwarmUri("sources/hls/audio/playlist.m3u8", UriKind.Relative), sizes["audio"])];
            var source = Assert.Single(manifest.VideoSources).Metadata;
            Assert.Equal(
                expectedVariants,
                source.Variants.Select(v => (v.Uri, v.Variant.Quality, v.Variant.Codecs, v.Variant.TotalSourceSize)));
            Assert.Equal(
                expectedAudioRenditions,
                source.AudioStreams.Select(r => (r.Uri, r.AudioStream.TotalSourceSize)));

            //the manifest read back lists them the same
            var publishedSource = Assert.Single(publishedManifest.Manifest!.VideoSources).Metadata;
            Assert.Equal(
                expectedVariants,
                publishedSource.Variants.Select(v => (v.Uri, v.Variant.Quality, v.Variant.Codecs, v.Variant.TotalSourceSize)));
            Assert.Equal(
                expectedAudioRenditions,
                publishedSource.AudioStreams.Select(r => (r.Uri, r.AudioStream.TotalSourceSize)));
        }

        [Fact]
        public async Task BuildVideoManifest_MapsAnEncodingOfAudioAloneToASourceWithItsAudioStreamsAndNoVariants()
        {
            // Action.
            var (manifest, publishedManifest) = await PublishAudioOnlyContentHelper(true);

            // Assert.
            //a content of audio alone has no aspect ratio, and its Hls source lists no variants. The audio of its master
            //playlist, a rendition that a stream with the audio alone lists too, is one audio stream, with the codecs
            //of the stream and the bytes of its files. The source weighs as the whole encoding
            Assert.True(manifest.IsAudioOnly);
            Assert.Null(manifest.AspectRatio);
            var (sourceUri, source) = Assert.Single(manifest.VideoSources);
            Assert.Equal(
                (new SwarmUri("sources/hls/master.m3u8", UriKind.Relative), VideoType.Hls),
                (sourceUri, source.VideoType));
            Assert.Empty(source.Variants);
            var encodingDirectory = new DirectoryInfo(Path.Combine(directory, "source", "audio-content"));
            (SwarmUri, string?, long)[] expectedAudioStreams =
            [
                (new SwarmUri("sources/hls/audio/playlist.m3u8", UriKind.Relative),
                    "mp4a.40.2",
                    encodingDirectory.GetDirectories("audio").Single().GetFiles().Sum(f => f.Length))
            ];
            Assert.Equal(
                expectedAudioStreams,
                source.AudioStreams.Select(a => (a.Uri, a.AudioStream.Codecs, a.AudioStream.TotalSourceSize)));
            Assert.Equal(
                encodingDirectory.GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length),
                source.TotalSourceSize);

            //it has its thumbnail, as a video
            Assert.NotNull(manifest.Thumbnail);

            //the mantaray manifest lists every file of the encoding at its path, with its content type
            Assert.Equal(
                [
                    ("sources/hls/audio/playlist.m3u8", "application/x-mpegURL", "playlist.m3u8"),
                    ("sources/hls/audio/playlist.m4s", "video/iso.segment", "playlist.m4s"),
                    ("sources/hls/master.m3u8", "application/x-mpegURL", "master.m3u8")
                ],
                (await ListMantarayFilesHelper(publishedManifest.Reference))
                    .Where(f => f.Path.StartsWith("sources/", StringComparison.Ordinal)));
        }

        [Fact]
        public async Task BuildVideoManifest_MapsAnMp4Encoding()
        {
            // Setup.
            var encodingDirectory = Directory.CreateDirectory(Path.Combine(directory, "mp4")).FullName;
            var video = await BuildVideoHelper(new Mp4VideoEncoding(
                TimeSpan.FromSeconds(12),
                encodingDirectory,
                [
                    new SingleFileVideoVariant(await BuildFileHelper(Path.Combine("mp4", "720.mp4"), 200, 1), 720, 1280),
                    new SingleFileVideoVariant(await BuildFileHelper(Path.Combine("mp4", "360.mp4"), 100, 2), 360, 640)
                ]));

            // Action.
            var manifest = videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt);

            // Assert.
            Assert.Equal(
                [
                    (new SwarmUri("sources/mp4/720.mp4", UriKind.Relative),
                        new VideoManifestVideoSource("720.mp4", VideoType.Mp4, "720p", 200, [], [], [], BuildReferenceHelper(1))),
                    (new SwarmUri("sources/mp4/360.mp4", UriKind.Relative),
                        new VideoManifestVideoSource("360.mp4", VideoType.Mp4, "360p", 100, [], [], [], BuildReferenceHelper(2)))
                ],
                manifest.VideoSources);
        }

        [Fact]
        public async Task BuildVideoManifest_MapsTheFilesOfAnEncodingOnlineByTheirPathInItsDirectory()
        {
            // Setup.
            //an Hls encoding read online: its directory is an url, as its files
            FileBase BuildOnlineFileHelper(string url, int referenceSeed) =>
                new(10, url.Split('/')[^1], uFileProvider.BuildNewUFile(new BasicUUri(url)), BuildReferenceHelper(referenceSeed));

            var video = await BuildVideoHelper(new HlsVideoEncoding(
                TimeSpan.FromSeconds(12),
                "https://example.com/videos/",
                BuildOnlineFileHelper("https://example.com/videos/master.m3u8", 1),
                [
                    new HlsVideoVariant(
                        BuildOnlineFileHelper("https://example.com/videos/720p/playlist.m3u8", 2),
                        [BuildOnlineFileHelper("https://example.com/videos/720p/0.ts", 3)],
                        720,
                        1280,
                        null,
                        null)
                ],
                [],
                [],
                []));

            // Action.
            var manifest = videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt);

            // Assert.
            var (uri, source) = Assert.Single(manifest.VideoSources);
            Assert.Equal(new SwarmUri("sources/hls/master.m3u8", UriKind.Relative), uri);
            Assert.Equal(
                [
                    new SwarmUri("sources/hls/720p/playlist.m3u8", UriKind.Relative),
                    new SwarmUri("sources/hls/720p/0.ts", UriKind.Relative)
                ],
                source.AdditionalFiles.Select(f => f.Uri));
        }

        [Fact]
        public async Task BuildVideoManifest_MapsTheFilesOfAnEncodingOnSwarmByTheirPathInItsDirectory()
        {
            // Setup.
            //the encoding of a video already published: its files are on Swarm, in the directory of its manifest
            var manifestReference = BuildReferenceHelper(9);
            var swarmUFile = new SwarmUFile(
                Mock.Of<ISwarmClient>(),
                new SwarmUUri(new SwarmAddress(manifestReference, "sources/mp4/720p.mp4")));
            var video = await BuildVideoHelper(new Mp4VideoEncoding(
                TimeSpan.FromSeconds(12),
                new SwarmAddress(manifestReference, "sources/mp4/").ToString(),
                [new SingleFileVideoVariant(new FileBase(200, "720p.mp4", swarmUFile, BuildReferenceHelper(1)), 720, 1280)]));

            // Action.
            var manifest = videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt);

            // Assert.
            var (uri, source) = Assert.Single(manifest.VideoSources);
            Assert.Equal(BuildReferenceHelper(1), source.ContentSwarmReference);
            Assert.Equal(new SwarmUri("sources/mp4/720p.mp4", UriKind.Relative), uri);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task BuildVideoManifest_MapsTheNsfwMarkerOfTheVideo(bool isNsfw)
        {
            // Setup.
            var video = await BuildVideoHelper(await BuildHlsVideoEncodingHelper(), isNsfw: isNsfw);

            // Action.
            var manifest = videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt);

            // Assert.
            Assert.Equal(isNsfw, manifest.IsNsfw);
        }

        [Fact]
        public async Task BuildVideoManifest_MapsTheSubtitlesAsCaptions()
        {
            // Setup.
            var subtitle = await SubtitleFile.BuildNewAsync(
                uFileProvider.BuildNewUFile(new BasicUUri(await CreateFileHelper("en.vtt", 20), UUriKind.LocalAbsolute)),
                "English",
                "en",
                BuildReferenceHelper(30),
                cancellationToken: TestContext.Current.CancellationToken);
            var video = await BuildVideoHelper(await BuildHlsVideoEncodingHelper(), subtitles: [subtitle]);

            // Action.
            var manifest = videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt);

            // Assert.
            Assert.Equal(
                [
                    (new SwarmUri("captions/en.vtt", UriKind.Relative),
                        new VideoManifestCaptionSource("English", "en", "en.vtt", BuildReferenceHelper(30)))
                ],
                manifest.CaptionSources);
        }

        [Fact]
        public async Task BuildVideoManifest_MapsTheTextsTheDatesAndTheOwnerOfTheVideo()
        {
            // Setup.
            var video = await BuildVideoHelper(await BuildHlsVideoEncodingHelper(TimeSpan.FromSeconds(42)));
            var updatedAt = CreatedAt.AddDays(1);

            // Action.
            var manifest = videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt, "personal data", updatedAt);

            // Assert.
            Assert.Equal(1280f / 720, manifest.AspectRatio);
            Assert.Equal(CreatedAt, manifest.CreatedAt);
            Assert.Equal("Description", manifest.Description);
            Assert.Equal(TimeSpan.FromSeconds(42), manifest.Duration);
            Assert.Equal(OwnerAddress, manifest.OwnerEthAddress);
            Assert.Equal("personal data", manifest.PersonalDataRaw);
            Assert.Equal("Title", manifest.Title);
            Assert.Equal(updatedAt, manifest.UpdatedAt);
        }

        [Fact]
        public async Task BuildVideoManifest_MapsTheThumbnailsWithTheirOwnAspectRatio()
        {
            // Setup.
            //a 16:9 video with 4:3 thumbnails
            var video = await BuildVideoHelper(
                await BuildHlsVideoEncodingHelper(),
                [
                    await BuildThumbnailFileHelper("480.jpg", 480, 360, 20),
                    await BuildThumbnailFileHelper("960.jpg", 960, 720, 21)
                ]);

            // Action.
            var manifest = videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt);

            // Assert.
            Assert.Equal(
                new VideoManifestImage(
                    4f / 3,
                    Blurhash,
                    [
                        new VideoManifestImageSource("480.jpg", ImageType.Jpeg, 480, BuildReferenceHelper(20)),
                        new VideoManifestImageSource("960.jpg", ImageType.Jpeg, 960, BuildReferenceHelper(21))
                    ]),
                manifest.Thumbnail);
        }

        [Theory]
        [InlineData("master.m3u8")]
        [InlineData("playlist.m3u8")]
        [InlineData("1.ts")]
        [InlineData("thumb.jpg")]
        [InlineData("en.vtt")]
        public async Task BuildVideoManifest_ThrowsWhenAFileHasNoSwarmReference(string fileWithoutReference)
        {
            // Setup.
            var subtitle = await SubtitleFile.BuildNewAsync(
                uFileProvider.BuildNewUFile(new BasicUUri(await CreateFileHelper("en.vtt", 20), UUriKind.LocalAbsolute)),
                "English",
                "en",
                fileWithoutReference == "en.vtt" ? (SwarmReference?)null : BuildReferenceHelper(30),
                cancellationToken: TestContext.Current.CancellationToken);
            var video = await BuildVideoHelper(
                await BuildHlsVideoEncodingHelper(fileWithoutReference: fileWithoutReference),
                [await BuildThumbnailFileHelper("thumb.jpg", 480, 270, fileWithoutReference == "thumb.jpg" ? null : 20)],
                [subtitle]);

            // Action.
            var exception = Assert.Throws<InvalidOperationException>(
                () => videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt));

            // Assert.
            Assert.Contains(fileWithoutReference, exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task BuildVideoManifest_ThrowsWithAnEncodingThatIsNotPublished()
        {
            // Setup.
            var video = await BuildVideoHelper(new UndefinedVideoEncoding(
                TimeSpan.FromSeconds(12),
                directory,
                [new SingleFileVideoVariant(await BuildFileHelper("source.mkv", 200, 1), 720, 1280)]));

            // Assert.
            Assert.Throws<InvalidOperationException>(
                () => videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt));
        }

        // Helpers.
        private async Task<FileBase> BuildFileHelper(string relativePath, int byteSize, int? referenceSeed)
        {
            var file = await uFileProvider.BuildLocalFileAsync(await CreateFileHelper(relativePath, byteSize));
            if (referenceSeed is not null)
                file.SwarmReference = BuildReferenceHelper(referenceSeed.Value);
            return file;
        }

        /// <summary>
        /// Build an Hls encoding of two variants, each with a playlist of 10 bytes and two segments of 100 and 50
        /// bytes, in its own directory. Every file is on Swarm, but the ones with the given name
        /// </summary>
        private async Task<HlsVideoEncoding> BuildHlsVideoEncodingHelper(
            TimeSpan? duration = null,
            string? fileWithoutReference = null)
        {
            var encodingDirectory = Directory.CreateDirectory(Path.Combine(directory, "hls")).FullName;

            var referenceSeed = 0;
            async Task<FileBase> BuildEncodingFileHelper(string relativePath, int byteSize)
            {
                referenceSeed++;
                return await BuildFileHelper(
                    Path.Combine("hls", relativePath),
                    byteSize,
                    Path.GetFileName(relativePath) == fileWithoutReference ? null : referenceSeed);
            }

            var masterFile = await BuildEncodingFileHelper("master.m3u8", 10);
            HlsVideoVariant[] variants =
            [
                new(
                    await BuildEncodingFileHelper(Path.Combine("720p", "playlist.m3u8"), 10),
                    [
                        await BuildEncodingFileHelper(Path.Combine("720p", "0.ts"), 100),
                        await BuildEncodingFileHelper(Path.Combine("720p", "1.ts"), 50)
                    ],
                    720,
                    1280,
                    "avc1.64001f,mp4a.40.2",
                    null),
                new(
                    await BuildEncodingFileHelper(Path.Combine("360p", "playlist.m3u8"), 10),
                    [
                        await BuildEncodingFileHelper(Path.Combine("360p", "0.ts"), 100),
                        await BuildEncodingFileHelper(Path.Combine("360p", "1.ts"), 50)
                    ],
                    360,
                    640,
                    null,
                    null)
            ];

            return new HlsVideoEncoding(duration ?? TimeSpan.FromSeconds(12), encodingDirectory, masterFile, variants, [], [], []);
        }

        /// <summary>
        /// Build a manifest as a read gives it, without the references of its entries
        /// </summary>
        private static VideoManifest BuildManifestHelper(VideoType[] videoSourceTypes, bool withThumbnail = true) =>
            VideoManifest.BuildManifestV2(
                1280f / 720,
                CreatedAt,
                "Description",
                TimeSpan.FromSeconds(12),
                "Title",
                OwnerAddress,
                null,
                videoSourceTypes.Select(t => new VideoManifestVideoSource("720", t, "720p", 200, [], [], [], null)),
                withThumbnail ?
                    new VideoManifestImage(1280f / 720, Blurhash, [new VideoManifestImageSource("480.jpg", ImageType.Jpeg, 480, null)]) :
                    null,
                []);

        private static SwarmReference BuildReferenceHelper(int seed) =>
            SwarmReference.FromString(seed.ToString("x64", CultureInfo.InvariantCulture));

        private ISwarmClient BuildSwarmClientHelper()
        {
            async Task<byte[]> ReadFileHelper(SwarmAddress address)
            {
                //the node holds every chunk: no need to look for their replicas
                await using var stream = await chunkService.GetFileStreamFromAddressAsync(
                    address,
                    ManifestPathResolver.IdentityResolver,
                    chunkStore,
                    RedundancyLevel.None);
                await using var content = new MemoryStream();
                await stream.CopyToAsync(content);
                return content.ToArray();
            }
            SwarmResponseHeaders BuildHeadersHelper(long contentLength) =>
                new(new Dictionary<string, IEnumerable<string>>
                {
                    ["Content-Length"] = [contentLength.ToString(CultureInfo.InvariantCulture)]
                });
            async Task<FileResponse> GetFileHelper(SwarmAddress address)
            {
                var content = await ReadFileHelper(address);
                return new FileResponse(BuildHeadersHelper(content.Length), new MemoryStream(content));
            }
            async Task<SwarmResponseHeaders?> GetFileHeadersHelper(SwarmAddress address) =>
                BuildHeadersHelper((await ReadFileHelper(address)).Length);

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
                .Returns(new InvocationFunc(invocation => GetFileHelper((SwarmAddress)invocation.Arguments[0]!)));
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
                .Returns(new InvocationFunc(invocation => GetFileHeadersHelper((SwarmAddress)invocation.Arguments[0]!)));
            return swarmClientMock.Object;
        }

        //the model decodes no image: any content is a thumbnail to it
        private async Task<ThumbnailFile> BuildThumbnailFileHelper(
            string fileName,
            int width,
            int height,
            int? referenceSeed) =>
            await ThumbnailFile.BuildNewAsync(
                uFileProvider.BuildNewUFile(new BasicUUri(await CreateFileHelper(fileName, 30), UUriKind.LocalAbsolute)),
                Blurhash,
                height,
                ImageType.Jpeg,
                width,
                referenceSeed is null ? (SwarmReference?)null : BuildReferenceHelper(referenceSeed.Value));

        private async Task<Models.Video> BuildVideoHelper(
            VideoEncodingBase videoEncoding,
            ThumbnailFile[]? thumbnails = null,
            SubtitleFile[]? subtitles = null,
            bool isNsfw = false) =>
            new(
                "Title",
                "Description",
                isNsfw,
                subtitles ?? [],
                thumbnails ?? [await BuildThumbnailFileHelper("thumb.jpg", 480, 270, 20)],
                videoEncoding);

        private async Task<string> CreateFileHelper(string relativePath, int byteSize)
        {
            var filePath = Path.Combine(directory, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            await File.WriteAllBytesAsync(filePath, new byte[byteSize]);
            return filePath;
        }

        //the name of the directory of a stream, which is of its playlist
        private static string GetStreamNameHelper(FileBase playlistFile) =>
            playlistFile.UUri.OriginalUri.Split('/')[^2];

        /// <summary>
        /// List the files of a mantaray manifest on the node, by their path
        /// </summary>
        /// <returns>The path, the content type and the name of each file</returns>
        private async Task<(string Path, string ContentType, string FileName)[]> ListMantarayFilesHelper(
            SwarmReference manifestReference)
        {
            List<(string, string, string)> files = [];
            async Task VisitNodeHelper(MantarayNodeBase node, string path)
            {
                await node.OnVisitingAsync();
                if (node.Metadata.TryGetValue(ManifestEntry.ContentTypeKey, out var contentType))
                    files.Add((path, contentType, node.Metadata[ManifestEntry.FilenameKey]));
                foreach (var fork in node.Forks.Values)
                    await VisitNodeHelper(fork.Node, path + fork.Prefix);
            }

            var manifest = ReferencedMantarayManifest.BuildNew(manifestReference, chunkStore, RedundancyLevel.None);
            await VisitNodeHelper((MantarayNodeBase)manifest.RootNode, "");
            return files.OrderBy(f => f.Item1, StringComparer.Ordinal).ToArray();
        }

        /// <summary>
        /// Publish on the node a content with the audio alone, as FFmpeg 9.1 encodes it with -hls_segment_type fmp4 and
        /// "-hls_flags single_file": a media playlist that lists by its parts a single media file. The encoding is read
        /// from its files, which get their references once their chunks are on the node, as an application does
        /// </summary>
        /// <param name="fromMasterPlaylist">Whether the encoding is read from the master playlist that FFmpeg writes,
        /// whose stream with the audio alone has the playlist of its audio rendition. Otherwise the media playlist is
        /// read alone, as a variant with the audio alone, and gets the master playlist that an application writes for
        /// it</param>
        /// <returns>The manifest written, with the references of its files, and the one read back</returns>
        private async Task<(VideoManifest Manifest, PublishedVideoManifest PublishedManifest)> PublishAudioOnlyContentHelper(
            bool fromMasterPlaylist)
        {
            var hlsService = new HlsService(uFileProvider);
            var encodingDirectory = Path.Combine(directory, "source", "audio-content");
            Directory.CreateDirectory(Path.Combine(encodingDirectory, "audio"));
            await File.WriteAllTextAsync(
                Path.Combine(encodingDirectory, "audio", "playlist.m4s"),
                "initialization section and segments of the audio");
            await File.WriteAllTextAsync(
                Path.Combine(encodingDirectory, "audio", "playlist.m3u8"),
                """
                #EXTM3U
                #EXT-X-VERSION:7
                #EXT-X-TARGETDURATION:6
                #EXT-X-MEDIA-SEQUENCE:0
                #EXT-X-PLAYLIST-TYPE:VOD
                #EXT-X-MAP:URI="playlist.m4s",BYTERANGE="765@0"
                #EXTINF:6.000000,
                #EXT-X-BYTERANGE:97157@765
                playlist.m4s
                #EXTINF:6.000000,
                #EXT-X-BYTERANGE:96913@97922
                playlist.m4s
                #EXT-X-ENDLIST

                """);

            // Read the encoding.
            HlsVideoEncoding encoding;
            var masterPath = Path.Combine(encodingDirectory, "master.m3u8");
            if (fromMasterPlaylist)
            {
                await File.WriteAllTextAsync(
                    masterPath,
                    """
                    #EXTM3U
                    #EXT-X-VERSION:7
                    #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="group_audio",NAME="audio_0",DEFAULT=YES,CHANNELS="2",URI="audio/playlist.m3u8"
                    #EXT-X-STREAM-INF:BANDWIDTH=129679,AVERAGE-BANDWIDTH=129583,CODECS="mp4a.40.2",AUDIO="group_audio"
                    audio/playlist.m3u8

                    """);
                var masterFile = await uFileProvider.BuildLocalFileAsync(masterPath);
                encoding = await hlsService.ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
                    masterFile,
                    null,
                    (await hlsService.TryParseHlsMasterPlaylistFromFileAsync(masterFile))!,
                    new Dictionary<string, (int Width, int Height)?>(),
                    chunkStore);
            }
            else
            {
                var playlistFile = await uFileProvider.BuildLocalFileAsync(
                    Path.Combine(encodingDirectory, "audio", "playlist.m3u8"));
                var playlist = (await hlsService.TryParseHlsMediaPlaylistFromFileAsync(playlistFile))!;
                var audioVariant = await hlsService.ParseAudioVariantFromHlsStreamPlaylistFileAsync(
                    playlistFile,
                    null,
                    playlist,
                    "mp4a.40.2",
                    chunkStore);

                //the application knows the bitrate and the codecs of the media it decoded
                await File.WriteAllTextAsync(
                    masterPath,
                    "#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=129679,CODECS=\"mp4a.40.2\"\naudio/playlist.m3u8\n");
                encoding = new HlsVideoEncoding(
                    playlist.Duration,
                    encodingDirectory,
                    await uFileProvider.BuildLocalFileAsync(masterPath),
                    [],
                    [audioVariant],
                    [],
                    []);
            }

            // Write the chunks of its files.
            foreach (var file in encoding.PlaylistFiles.Concat(encoding.MediaFiles).Prepend(encoding.MasterFile))
            {
                await using var stream = await file.ReadToStreamAsync();
                file.SwarmReference = await chunkService.WriteDataChunksAsync(chunkStore, stream);
            }

            return await PublishEncodingHelper(encoding);
        }

        /// <summary>
        /// Publish on the node a video of the given encoding, two thumbnails of a ratio that is not the one of the
        /// video, and a subtitle: the chunks of its files, then its manifest
        /// </summary>
        /// <param name="videoEncoding">The encoding of the video</param>
        /// <param name="asManifest2">Whether the manifest is written as a 2.1 one, as it was before 3.0</param>
        /// <param name="isNsfw">Whether the video is marked as not safe for work</param>
        /// <returns>The manifest written as 3.0, with the references of its files, and the one read back</returns>
        private async Task<(VideoManifest Manifest, PublishedVideoManifest PublishedManifest)> PublishEncodingHelper(
            VideoEncodingBase videoEncoding,
            bool asManifest2 = false,
            bool isNsfw = false)
        {
            // Thumbnails and subtitles.
            List<ThumbnailFile> thumbnails = [];
            foreach (var (width, height) in new[] { (480, 360), (960, 720) })
            {
                var thumbnailFile = await PublishSourceFileHelper($"{width}.jpg", $"thumbnail of width {width}");
                thumbnails.Add(await ThumbnailFile.BuildNewAsync(
                    uFileProvider.BuildNewUFile(thumbnailFile.UUri),
                    Blurhash,
                    height,
                    ImageType.Jpeg,
                    width,
                    thumbnailFile.SwarmReference));
            }

            var subtitleFile = await PublishSourceFileHelper("en.vtt", "WEBVTT\n\n00:00.000 --> 00:02.000\nHello\n");
            var subtitle = await SubtitleFile.BuildNewAsync(
                uFileProvider.BuildNewUFile(subtitleFile.UUri),
                "English",
                "en",
                subtitleFile.SwarmReference);

            // Publish.
            var manifest = videoMappingService.BuildVideoManifest(
                new Models.Video("Title", "Description", isNsfw, [subtitle], thumbnails.ToArray(), videoEncoding),
                OwnerAddress,
                CreatedAt,
                "personal data");
            var manifestReference = asManifest2 ?
                await WriteManifest2ChunksHelper(manifest, (HlsVideoEncoding)videoEncoding) :
                await videoManifestService.CreateVideoManifestChunksAsync(manifest, chunkStore.DirectoryPath);

            return (manifest, await videoManifestService.GetPublishedVideoManifestAsync(manifestReference, chunkStore));
        }

        /// <summary>
        /// Publish on the node a video of an Hls encoding of fragmented MP4 streams, as FFmpeg 9.1 writes it with
        /// -hls_segment_type fmp4: two AV1 variants, and an H.264 one at the height of the lower. Each stream has its
        /// initialization section beside its segments, and every file has a content of its own
        /// </summary>
        /// <param name="hasSharedAudio">Whether the audio is in a rendition of its own, in "audio", that the variants
        /// share, instead of being in each variant</param>
        /// <param name="asManifest2">Whether the manifest is written as a 2.1 one, as it was before 3.0</param>
        /// <returns>The manifest written as 3.0, with the references of its files, and the one read back</returns>
        private async Task<(VideoManifest Manifest, PublishedVideoManifest PublishedManifest)> PublishFmp4VideoHelper(
            bool hasSharedAudio,
            bool asManifest2 = false)
        {
            (string Name, int Height, int Width, string Codecs, int SegmentCount)[] streams =
            [
                ("720p", 720, 1280, "av01.0.05M.08,mp4a.40.2", 2),
                ("360p", 360, 640, "av01.0.01M.08,mp4a.40.2", 2),
                ("360p-avc1", 360, 640, "avc1.64001e,mp4a.40.2", 1)
            ];

            var audioRendition = hasSharedAudio ?
                new HlsRendition(
                    await PublishSourceFileHelper(
                        Path.Combine("video", "audio", "playlist.m3u8"),
                        "#EXTM3U\n#EXT-X-VERSION:7\n#EXT-X-TARGETDURATION:4\n#EXT-X-MAP:URI=\"init_3.mp4\"\n" +
                        "#EXTINF:4.0,\n0.m4s\n#EXTINF:2.0,\n1.m4s\n#EXT-X-ENDLIST\n"),
                    [
                        await PublishSourceFileHelper(Path.Combine("video", "audio", "init_3.mp4"), "initialization section of the audio"),
                        await PublishSourceFileHelper(Path.Combine("video", "audio", "0.m4s"), "segment 0.m4s of the audio"),
                        await PublishSourceFileHelper(Path.Combine("video", "audio", "1.m4s"), "segment 1.m4s of the audio")
                    ],
                    HlsRenditionType.Audio,
                    "audio_0",
                    null) :
                null;

            List<HlsVideoVariant> variants = [];
            for (var i = 0; i < streams.Length; i++)
            {
                var (name, height, width, codecs, segmentCount) = streams[i];
                var segmentNames = Enumerable.Range(0, segmentCount).Select(s => $"{s}.m4s").ToArray();

                List<FileBase> streamFiles =
                [
                    await PublishSourceFileHelper(Path.Combine("video", name, $"init_{i}.mp4"), $"initialization section of {name}")
                ];
                foreach (var segmentName in segmentNames)
                    streamFiles.Add(await PublishSourceFileHelper(Path.Combine("video", name, segmentName), $"segment {segmentName} of {name}"));

                variants.Add(new HlsVideoVariant(
                    await PublishSourceFileHelper(
                        Path.Combine("video", name, "playlist.m3u8"),
                        $"#EXTM3U\n#EXT-X-VERSION:7\n#EXT-X-TARGETDURATION:6\n#EXT-X-MAP:URI=\"init_{i}.mp4\"\n" +
                        string.Concat(segmentNames.Select(s => $"#EXTINF:3.0,\n{s}\n")) +
                        "#EXT-X-ENDLIST\n"),
                    streamFiles.ToArray(),
                    height,
                    width,
                    codecs,
                    audioRendition));
            }

            var audioGroup = hasSharedAudio ? ",AUDIO=\"group_aac\"" : "";

            return await PublishEncodingHelper(new HlsVideoEncoding(
                TimeSpan.FromSeconds(6),
                Path.Combine(directory, "source", "video"),
                await PublishSourceFileHelper(
                    Path.Combine("video", "master.m3u8"),
                    "#EXTM3U\n#EXT-X-VERSION:7\n" +
                    (hasSharedAudio ?
                        "#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"group_aac\",NAME=\"audio_0\",DEFAULT=YES,CHANNELS=\"1\",URI=\"audio/playlist.m3u8\"\n" :
                        "") +
                    string.Concat(streams.Select(s =>
                        $"#EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION={s.Width}x{s.Height},CODECS=\"{s.Codecs}\"{audioGroup}\n{s.Name}/playlist.m3u8\n"))),
                variants.ToArray(),
                [],
                audioRendition is null ? [] : [audioRendition],
                []),
                asManifest2);
        }

        /// <summary>
        /// Publish on the node an Hls video whose master playlist lists a playlist of every kind: the audio of two
        /// languages, the subtitles, a video stream with its resolution and one that declares nothing, a stream with the
        /// audio alone that is the audio of the first language, one that declares nothing, and an i-frame stream that
        /// lists the segment of the first video stream
        /// </summary>
        /// <returns>The manifest written, with the references of its files, and the one read back</returns>
        private async Task<(VideoManifest Manifest, PublishedVideoManifest PublishedManifest)> PublishHlsVideoWithEveryPlaylistHelper(
            bool asManifest2 = false)
        {
            Dictionary<string, (FileBase PlaylistFile, FileBase[] MediaFiles)> streams = [];
            foreach (var (name, segmentName) in new[]
                     {
                         ("720p", "0.ts"), ("360p", "0.ts"), ("en", "0.aac"), ("it", "0.aac"), ("low", "0.aac"), ("subs", "0.vtt")
                     })
                streams[name] = (
                    await PublishSourceFileHelper(
                        Path.Combine("video", name, "playlist.m3u8"),
                        $"#EXTM3U\n#EXT-X-TARGETDURATION:6\n#EXTINF:6.0,\n{segmentName}\n#EXT-X-ENDLIST\n"),
                    [await PublishSourceFileHelper(Path.Combine("video", name, segmentName), $"segment of {name}")]);

            var englishAudio = new HlsRendition(streams["en"].PlaylistFile, streams["en"].MediaFiles, HlsRenditionType.Audio, "English", "en");
            return await PublishEncodingHelper(
                new HlsVideoEncoding(
                    TimeSpan.FromSeconds(6),
                    Path.Combine(directory, "source", "video"),
                    await PublishSourceFileHelper(
                        Path.Combine("video", "master.m3u8"),
                        """
                        #EXTM3U
                        #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="English",LANGUAGE="en",DEFAULT=YES,URI="en/playlist.m3u8"
                        #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="Italiano",LANGUAGE="it",URI="it/playlist.m3u8"
                        #EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID="subs",NAME="English",LANGUAGE="en",URI="subs/playlist.m3u8"
                        #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720,CODECS="avc1.64001f,mp4a.40.2",AUDIO="aac",SUBTITLES="subs"
                        720p/playlist.m3u8
                        #EXT-X-STREAM-INF:BANDWIDTH=1000000,AUDIO="aac",SUBTITLES="subs"
                        360p/playlist.m3u8
                        #EXT-X-STREAM-INF:BANDWIDTH=77483,CODECS="mp4a.40.2",AUDIO="aac"
                        en/playlist.m3u8
                        #EXT-X-STREAM-INF:BANDWIDTH=32000
                        low/playlist.m3u8
                        #EXT-X-I-FRAME-STREAM-INF:BANDWIDTH=86000,RESOLUTION=1280x720,URI="720p/iframes.m3u8"

                        """),
                    [
                        new HlsVideoVariant(streams["720p"].PlaylistFile, streams["720p"].MediaFiles, 720, 1280, "avc1.64001f,mp4a.40.2", englishAudio),
                        new HlsVideoVariant(streams["360p"].PlaylistFile, streams["360p"].MediaFiles, 360, 640, null, englishAudio)
                    ],
                    [
                        new HlsAudioVariant(streams["en"].PlaylistFile, streams["en"].MediaFiles, "mp4a.40.2"),
                        new HlsAudioVariant(streams["low"].PlaylistFile, streams["low"].MediaFiles, null)
                    ],
                    [
                        englishAudio,
                        new HlsRendition(streams["it"].PlaylistFile, streams["it"].MediaFiles, HlsRenditionType.Audio, "Italiano", "it"),
                        new HlsRendition(streams["subs"].PlaylistFile, streams["subs"].MediaFiles, HlsRenditionType.Subtitles, "English", "en")
                    ],
                    [
                        new HlsIFramePlaylist(
                            await PublishSourceFileHelper(
                                Path.Combine("video", "720p", "iframes.m3u8"),
                                "#EXTM3U\n#EXT-X-TARGETDURATION:6\n#EXT-X-I-FRAMES-ONLY\n#EXTINF:6.0,\n#EXT-X-BYTERANGE:4@0\n0.ts\n#EXT-X-ENDLIST\n"),
                            streams["720p"].MediaFiles)
                    ]),
                asManifest2);
        }

        /// <summary>
        /// Write a file in the source directory, and its chunks on the node
        /// </summary>
        /// <returns>The file, with its reference</returns>
        private async Task<FileBase> PublishSourceFileHelper(string relativePath, string content)
        {
            var filePath = Path.Combine(directory, "source", relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            await File.WriteAllTextAsync(filePath, content);

            var file = await uFileProvider.BuildLocalFileAsync(filePath);
            await using var stream = await file.ReadToStreamAsync();
            file.SwarmReference = await chunkService.WriteDataChunksAsync(chunkStore, stream);
            return file;
        }

        /// <summary>
        /// Publish on the node a video of two variants: every file has a content of its own, and the playlists of an
        /// Hls encoding list their real files
        /// </summary>
        /// <returns>The manifest written, with the references of its files, and the one read back</returns>
        private async Task<(VideoManifest Manifest, PublishedVideoManifest PublishedManifest)> PublishVideoHelper(
            bool isHls,
            (int Height, int Width)[]? resolutions = null,
            bool isNsfw = false,
            TimeSpan? duration = null)
        {
            // Encoding.
            var encodingDirectory = Path.Combine(directory, "source", "video");
            resolutions ??= [(720, 1280), (360, 640)];
            VideoEncodingBase videoEncoding;
            if (isHls)
            {
                List<HlsVideoVariant> variants = [];
                foreach (var (height, width) in resolutions)
                    variants.Add(new HlsVideoVariant(
                        await PublishSourceFileHelper(
                            Path.Combine("video", $"{height}p", "playlist.m3u8"),
                            "#EXTM3U\n#EXT-X-VERSION:3\n#EXT-X-TARGETDURATION:6\n#EXTINF:6.0,\n0.ts\n#EXTINF:6.0,\n1.ts\n#EXT-X-ENDLIST\n"),
                        [
                            await PublishSourceFileHelper(Path.Combine("video", $"{height}p", "0.ts"), $"segment 0 of {height}p"),
                            await PublishSourceFileHelper(Path.Combine("video", $"{height}p", "1.ts"), $"segment 1 of {height}p")
                        ],
                        height,
                        width,
                        codecs: null,
                        audioRendition: null));

                videoEncoding = new HlsVideoEncoding(
                    duration ?? TimeSpan.FromSeconds(12),
                    encodingDirectory,
                    await PublishSourceFileHelper(
                        Path.Combine("video", "master.m3u8"),
                        "#EXTM3U\n" + string.Concat(resolutions.Select(r =>
                            $"#EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION={r.Width}x{r.Height}\n{r.Height}p/playlist.m3u8\n"))),
                    variants.ToArray(),
                    [],
                    [],
                    []);
            }
            else
            {
                List<SingleFileVideoVariant> variants = [];
                foreach (var (height, width) in resolutions)
                    variants.Add(new SingleFileVideoVariant(
                        await PublishSourceFileHelper(Path.Combine("video", $"{height}.mp4"), $"video content of {height}p"),
                        height,
                        width));

                videoEncoding = new Mp4VideoEncoding(TimeSpan.FromSeconds(12), encodingDirectory, variants.ToArray());
            }

            return await PublishEncodingHelper(videoEncoding, isNsfw: isNsfw);
        }

        /// <summary>
        /// Write on the node a video manifest as a 2.1 one, with the files of the 3.0 manifest of the same Hls
        /// encoding: its details list the master playlist with size 0, then the playlist of each stream, with its
        /// quality and its size, and the one of each audio rendition, with its size
        /// </summary>
        /// <returns>The reference of the manifest</returns>
        private async Task<SwarmReference> WriteManifest2ChunksHelper(
            VideoManifest manifest,
            HlsVideoEncoding videoEncoding)
        {
            string GetSourcePathHelper(FileBase file) =>
                "sources/hls/" + Path.GetRelativePath(videoEncoding.EncodingDirectoryPath!, file.UUri.OriginalUri)
                    .Replace(Path.DirectorySeparatorChar, '/');

            // Preview and details.
            //the preview of a 2.1 is the one of a 3.0, but for its version
            var preview = manifest.SerializePreviewManifest()
                .Replace("\"v\":\"3.0\"", "\"v\":\"2.1\"", StringComparison.Ordinal);
            JsonArray sources = [new JsonObject { ["type"] = "hls", ["path"] = "sources/hls/master.m3u8", ["size"] = 0 }];
            foreach (var variant in videoEncoding.Variants)
                sources.Add(new JsonObject
                {
                    ["type"] = "hls",
                    ["quality"] = variant.QualityLabel,
                    ["path"] = GetSourcePathHelper(variant.EntryFile),
                    ["size"] = variant.TotalByteSize
                });
            foreach (var audioRendition in videoEncoding.Renditions.Where(r => r.Type == HlsRenditionType.Audio))
                sources.Add(new JsonObject
                {
                    ["type"] = "hls",
                    ["path"] = GetSourcePathHelper(audioRendition.PlaylistFile),
                    ["size"] = audioRendition.TotalByteSize
                });
            var details = JsonNode.Parse(manifest.SerializeDetailsManifest())!;
            details["sources"] = sources;

            // Mantaray manifest.
            //the files of the 3.0 manifest, each with its content type and its name
            var mantarayManifest = new WritableMantarayManifest(
                chunkStore,
                new FakePostageStamper(),
                RedundancyLevel.None,
                false,
                0,
                null);
            mantarayManifest.Add(
                MantarayManifestBase.RootPath,
                ManifestEntry.NewDirectory(new Dictionary<string, string> { [ManifestEntry.WebsiteIndexDocPathKey] = "preview" }));
            var (masterUri, masterSource) = manifest.VideoSources.Single();
            IEnumerable<(SwarmUri Uri, SwarmReference Reference, string ContentType, string FileName)> files =
            [
                (new SwarmUri("preview", UriKind.Relative),
                    await chunkService.WriteDataChunksAsync(chunkStore, Encoding.UTF8.GetBytes(preview)),
                    "application/json",
                    "preview"),
                (new SwarmUri("details", UriKind.Relative),
                    await chunkService.WriteDataChunksAsync(chunkStore, Encoding.UTF8.GetBytes(details.ToJsonString())),
                    "application/json",
                    "details"),
                (masterUri, masterSource.ContentSwarmReference!.Value, masterSource.MimeContentType, masterSource.FileName),
                ..masterSource.AdditionalFiles.Select(f => (f.Uri, f.File.SwarmReference, f.File.MimeContentType, f.File.FileName)),
                ..manifest.Thumbnail!.Sources.Select(s =>
                    (s.Uri, s.Metadata.ContentSwarmReference!.Value, s.Metadata.MimeContentType, s.Metadata.FileName)),
                ..manifest.CaptionSources.Select(s =>
                    (s.Uri, s.Source.ContentSwarmReference!.Value, s.Source.MimeContentType, s.Source.FileName))
            ];
            foreach (var (uri, reference, contentType, fileName) in files)
                mantarayManifest.Add(
                    uri.ToString(),
                    ManifestEntry.NewFile(
                        reference,
                        new Dictionary<string, string>
                        {
                            [ManifestEntry.ContentTypeKey] = contentType,
                            [ManifestEntry.FilenameKey] = fileName
                        }));

            return await mantarayManifest.GetReferenceAsync(new Hasher());
        }
    }
}
