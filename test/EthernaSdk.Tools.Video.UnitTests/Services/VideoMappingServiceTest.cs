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
            var video = await videoMappingService.BuildVideoAsync(publishedManifest, chunkStore);

            // Assert.
            //every file is found again with its reference, at the same path: publishing the video again changes
            //nothing of the manifest, and writes no file
            Assert.Equal(manifest, videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt, "personal data"));
        }

        [Fact]
        public async Task BuildVideoAsync_RebuildsAnFmp4HlsEncodingWithTheInitializationSectionsOfItsStreams()
        {
            // Setup.
            var (manifest, publishedManifest) = await PublishFmp4VideoHelper(false);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(publishedManifest, chunkStore);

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
                manifest.VideoSources.Skip(1).SelectMany(s =>
                    s.Metadata.AdditionalFiles.Select(f => (SwarmReference?)f.File.SwarmReference)
                        .Prepend(s.Metadata.ContentSwarmReference)),
                files.Select(f => f.SwarmReference));

            //and so the sizes, the paths and the files of the manifest are the same again
            Assert.Equal(manifest, videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt, "personal data"));
        }

        [Fact]
        public async Task BuildVideoAsync_RebuildsAnHlsEncodingFromItsMasterPlaylist()
        {
            // Setup.
            var (manifest, publishedManifest) = await PublishVideoHelper(isHls: true);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(publishedManifest, chunkStore);

            // Assert.
            var encoding = Assert.IsType<HlsVideoEncoding>(video.VideoEncoding);
            Assert.Equal(TimeSpan.FromSeconds(12), encoding.Duration);
            Assert.Equal($"{publishedManifest.Reference}/sources/hls/", encoding.EncodingDirectoryPath);
            Assert.NotNull(encoding.MasterFile);
            Assert.Equal("master.m3u8", encoding.MasterFile.FileName);
            Assert.Equal([(720, 1280), (360, 640)], encoding.Variants.Select(v => (v.Height, v.Width)));

            //the files are the ones of the manifest, with their references, and they stay on Swarm
            var files = encoding.Variants.Cast<HlsVideoVariant>()
                .SelectMany(v => v.MediaFiles.Prepend(v.EntryFile))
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
        public async Task BuildVideoAsync_RebuildsAnMp4Encoding()
        {
            // Setup.
            var (manifest, publishedManifest) = await PublishVideoHelper(isHls: false);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(publishedManifest, chunkStore);

            // Assert.
            var encoding = Assert.IsType<Mp4VideoEncoding>(video.VideoEncoding);
            Assert.Equal(TimeSpan.FromSeconds(12), encoding.Duration);
            Assert.Equal($"{publishedManifest.Reference}/sources/mp4/", encoding.EncodingDirectoryPath);
            Assert.Null(encoding.MasterFile);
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
            var video = await videoMappingService.BuildVideoAsync(publishedManifest, chunkStore);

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
            var video = await videoMappingService.BuildVideoAsync(publishedManifest, chunkStore);

            // Assert.
            //the audio rendition is read again from the master playlist, with its files and the references they were
            //published with
            var encoding = Assert.IsType<HlsVideoEncoding>(video.VideoEncoding);
            var audioRendition = Assert.Single(encoding.AudioRenditions);
            var files = audioRendition.MediaFiles.Prepend(audioRendition.PlaylistFile).ToArray();
            Assert.Equal(["playlist.m3u8", "init_3.mp4", "0.m4s", "1.m4s"], files.Select(f => f.FileName));
            var audioSource = manifest.VideoSources.Single(s => s.Uri.ToString() == "sources/hls/audio/playlist.m3u8");
            Assert.Equal(
                audioSource.Metadata.AdditionalFiles.Select(f => (SwarmReference?)f.File.SwarmReference)
                    .Prepend(audioSource.Metadata.ContentSwarmReference),
                files.Select(f => f.SwarmReference));

            //and so the manifest is the same again, with its audio source
            Assert.Equal(manifest, videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt, "personal data"));
        }

        [Fact]
        public async Task BuildVideoAsync_RebuildsTheSubtitles()
        {
            // Setup.
            var (manifest, publishedManifest) = await PublishVideoHelper(isHls: true);

            // Action.
            var video = await videoMappingService.BuildVideoAsync(publishedManifest, chunkStore);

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
            var video = await videoMappingService.BuildVideoAsync(publishedManifest, chunkStore);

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
            var video = await videoMappingService.BuildVideoAsync(publishedManifest, chunkStore);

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
                () => videoMappingService.BuildVideoAsync(publishedManifest, chunkStore));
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
                () => videoMappingService.BuildVideoAsync(publishedManifest, chunkStore));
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
                () => videoMappingService.BuildVideoAsync(publishedManifest, chunkStore));
        }

        [Theory]
        [InlineData(new VideoType[0])]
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
                () => videoMappingService.BuildVideoAsync(publishedManifest, chunkStore));
        }

        [Fact]
        public async Task BuildVideoManifest_ListsTheAudioRenditionOfAnHlsEncodingAsASource()
        {
            // Action.
            var (manifest, publishedManifest) = await PublishFmp4VideoHelper(true);

            // Assert.
            //the audio rendition is a source after the variants, without quality, at the path of its playlist, which
            //the Dapp recognizes as an audio only source. Its size is the one of its files, as the one of a variant
            var sizes = new[] { "720p", "360p", "360p-avc1", "audio" }.ToDictionary(
                streamDirectory => streamDirectory,
                streamDirectory => new DirectoryInfo(Path.Combine(directory, "source", "video", streamDirectory))
                    .GetFiles()
                    .Sum(f => f.Length));
            (SwarmUri, string?, long)[] expectedSources =
            [
                (new SwarmUri("sources/hls/master.m3u8", UriKind.Relative), null, 0),
                (new SwarmUri("sources/hls/720p/playlist.m3u8", UriKind.Relative), "720p", sizes["720p"]),
                (new SwarmUri("sources/hls/360p/playlist.m3u8", UriKind.Relative), "360p", sizes["360p"]),
                (new SwarmUri("sources/hls/360p-avc1/playlist.m3u8", UriKind.Relative), "360p", sizes["360p-avc1"]),
                (new SwarmUri("sources/hls/audio/playlist.m3u8", UriKind.Relative), null, sizes["audio"])
            ];
            Assert.Equal(expectedSources, manifest.VideoSources.Select(s => (s.Uri, s.Metadata.Quality, s.Metadata.TotalSourceSize)));

            //its initialization section and its segments are its additional files, for the mantaray manifest
            Assert.Equal(
                [
                    (new SwarmUri("sources/hls/audio/init_3.mp4", UriKind.Relative), "video/mp4"),
                    (new SwarmUri("sources/hls/audio/0.m4s", UriKind.Relative), "video/iso.segment"),
                    (new SwarmUri("sources/hls/audio/1.m4s", UriKind.Relative), "video/iso.segment")
                ],
                manifest.VideoSources.Last().Metadata.AdditionalFiles.Select(f => (f.Uri, f.File.MimeContentType)));

            //the manifest is published, and read back valid with the same sources
            Assert.Empty(publishedManifest.ValidationErrors);
            Assert.Equal(
                expectedSources,
                publishedManifest.Manifest!.VideoSources.Select(s => (s.Uri, s.Metadata.Quality, s.Metadata.TotalSourceSize)));
        }

        [Fact]
        public async Task BuildVideoManifest_ListsTheInitializationSectionsOfFmp4StreamsAsAdditionalFiles()
        {
            // Action.
            var (manifest, publishedManifest) = await PublishFmp4VideoHelper(false);

            // Assert.
            //the two variants of the same height have the same quality, and are told apart by their path
            (SwarmUri, string?)[] expectedSources =
            [
                (new SwarmUri("sources/hls/master.m3u8", UriKind.Relative), null),
                (new SwarmUri("sources/hls/720p/playlist.m3u8", UriKind.Relative), "720p"),
                (new SwarmUri("sources/hls/360p/playlist.m3u8", UriKind.Relative), "360p"),
                (new SwarmUri("sources/hls/360p-avc1/playlist.m3u8", UriKind.Relative), "360p")
            ];
            Assert.Equal(expectedSources, manifest.VideoSources.Select(s => (s.Uri, s.Metadata.Quality)));

            //the initialization section of each stream is an additional file of its source, before the segments,
            //with its content type for the mantaray manifest
            Assert.Equal(
                [
                    (new SwarmUri("sources/hls/720p/init_0.mp4", UriKind.Relative), "video/mp4"),
                    (new SwarmUri("sources/hls/720p/0.m4s", UriKind.Relative), "video/iso.segment"),
                    (new SwarmUri("sources/hls/720p/1.m4s", UriKind.Relative), "video/iso.segment"),
                    (new SwarmUri("sources/hls/360p/init_1.mp4", UriKind.Relative), "video/mp4"),
                    (new SwarmUri("sources/hls/360p/0.m4s", UriKind.Relative), "video/iso.segment"),
                    (new SwarmUri("sources/hls/360p/1.m4s", UriKind.Relative), "video/iso.segment"),
                    (new SwarmUri("sources/hls/360p-avc1/init_2.mp4", UriKind.Relative), "video/mp4"),
                    (new SwarmUri("sources/hls/360p-avc1/0.m4s", UriKind.Relative), "video/iso.segment")
                ],
                manifest.VideoSources.SelectMany(s => s.Metadata.AdditionalFiles).Select(f => (f.Uri, f.File.MimeContentType)));

            //the manifest is published, and read back valid with the same sources
            Assert.Empty(publishedManifest.ValidationErrors);
            Assert.Equal(expectedSources, publishedManifest.Manifest!.VideoSources.Select(s => (s.Uri, s.Metadata.Quality)));
        }

        [Fact]
        public async Task BuildVideoManifest_ListsTheSegmentsOfAnHlsStreamAsAdditionalFiles()
        {
            // Setup.
            var video = await BuildVideoHelper(await BuildHlsVideoEncodingHelper());

            // Action.
            var manifest = videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt);

            // Assert.
            //the master playlist is the first source, recognized by its size, and every path is relative to the
            //directory of the encoding, with '/' on every system
            Assert.Equal(
                [
                    (new SwarmUri("sources/hls/master.m3u8", UriKind.Relative),
                        new VideoManifestVideoSource("master.m3u8", VideoType.Hls, null, 0, [], BuildReferenceHelper(1))),
                    (new SwarmUri("sources/hls/720p/playlist.m3u8", UriKind.Relative),
                        new VideoManifestVideoSource(
                            "720p/playlist.m3u8",
                            VideoType.Hls,
                            "720p",
                            10 + 100 + 50,
                            [
                                new VideoManifestVideoSourceAdditionalFile("720p/0.ts", BuildReferenceHelper(3)),
                                new VideoManifestVideoSourceAdditionalFile("720p/1.ts", BuildReferenceHelper(4))
                            ],
                            BuildReferenceHelper(2))),
                    (new SwarmUri("sources/hls/360p/playlist.m3u8", UriKind.Relative),
                        new VideoManifestVideoSource(
                            "360p/playlist.m3u8",
                            VideoType.Hls,
                            "360p",
                            10 + 100 + 50,
                            [
                                new VideoManifestVideoSourceAdditionalFile("360p/0.ts", BuildReferenceHelper(6)),
                                new VideoManifestVideoSourceAdditionalFile("360p/1.ts", BuildReferenceHelper(7))
                            ],
                            BuildReferenceHelper(5)))
                ],
                manifest.VideoSources);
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
                        new VideoManifestVideoSource("720.mp4", VideoType.Mp4, "720p", 200, [], BuildReferenceHelper(1))),
                    (new SwarmUri("sources/mp4/360.mp4", UriKind.Relative),
                        new VideoManifestVideoSource("360.mp4", VideoType.Mp4, "360p", 100, [], BuildReferenceHelper(2)))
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
                        1280)
                ],
                []));

            // Action.
            var manifest = videoMappingService.BuildVideoManifest(video, OwnerAddress, CreatedAt);

            // Assert.
            Assert.Equal(
                [
                    new SwarmUri("sources/hls/master.m3u8", UriKind.Relative),
                    new SwarmUri("sources/hls/720p/playlist.m3u8", UriKind.Relative)
                ],
                manifest.VideoSources.Select(s => s.Uri));
            Assert.Equal(
                [new SwarmUri("sources/hls/720p/0.ts", UriKind.Relative)],
                manifest.VideoSources.SelectMany(s => s.Metadata.AdditionalFiles).Select(f => f.Uri));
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

        [Fact]
        public async Task BuildVideoManifest_MapsTheSubtitlesAsCaptions()
        {
            // Setup.
            var subtitle = await SubtitleFile.BuildNewAsync(
                uFileProvider.BuildNewUFile(new BasicUUri(await CreateFileHelper("en.vtt", 20), UUriKind.LocalAbsolute)),
                "English",
                "en",
                BuildReferenceHelper(30));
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
                fileWithoutReference == "en.vtt" ? (SwarmReference?)null : BuildReferenceHelper(30));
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
                    1280),
                new(
                    await BuildEncodingFileHelper(Path.Combine("360p", "playlist.m3u8"), 10),
                    [
                        await BuildEncodingFileHelper(Path.Combine("360p", "0.ts"), 100),
                        await BuildEncodingFileHelper(Path.Combine("360p", "1.ts"), 50)
                    ],
                    360,
                    640)
            ];

            return new HlsVideoEncoding(duration ?? TimeSpan.FromSeconds(12), encodingDirectory, masterFile, variants, []);
        }

        /// <summary>
        /// Build a manifest as a read gives it, without the references of its entries
        /// </summary>
        private static VideoManifest BuildManifestHelper(VideoType[] videoSourceTypes, bool withThumbnail = true) =>
            new(
                1280f / 720,
                CreatedAt,
                "Description",
                TimeSpan.FromSeconds(12),
                "Title",
                OwnerAddress,
                null,
                videoSourceTypes.Select(t => new VideoManifestVideoSource("720", t, "720p", 200, [], null)),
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
                using var content = new MemoryStream();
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
            SubtitleFile[]? subtitles = null) =>
            new(
                "Title",
                "Description",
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

        /// <summary>
        /// Publish on the node a video of the given encoding, two thumbnails of a ratio that is not the one of the
        /// video, and a subtitle: the chunks of its files, then its manifest
        /// </summary>
        /// <returns>The manifest written, with the references of its files, and the one read back</returns>
        private async Task<(VideoManifest Manifest, PublishedVideoManifest PublishedManifest)> PublishEncodingHelper(
            VideoEncodingBase videoEncoding)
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
                new Models.Video("Title", "Description", [subtitle], thumbnails.ToArray(), videoEncoding),
                OwnerAddress,
                CreatedAt,
                "personal data");
            var manifestReference = await videoManifestService.CreateVideoManifestChunksAsync(manifest, chunkStore.DirectoryPath);

            return (manifest, await videoManifestService.GetPublishedVideoManifestAsync(manifestReference, chunkStore));
        }

        /// <summary>
        /// Publish on the node a video of an Hls encoding of fragmented MP4 streams, as FFmpeg 9.1 writes it with
        /// -hls_segment_type fmp4: two AV1 variants, and an H.264 one at the height of the lower. Each stream has its
        /// initialization section beside its segments, and every file has a content of its own
        /// </summary>
        /// <param name="hasSharedAudio">Whether the audio is in a rendition of its own, in "audio", that the variants
        /// share, instead of being in each variant</param>
        /// <returns>The manifest written, with the references of its files, and the one read back</returns>
        private async Task<(VideoManifest Manifest, PublishedVideoManifest PublishedManifest)> PublishFmp4VideoHelper(
            bool hasSharedAudio)
        {
            (string Name, int Height, int Width, string Codecs, int SegmentCount)[] streams =
            [
                ("720p", 720, 1280, "av01.0.05M.08,mp4a.40.2", 2),
                ("360p", 360, 640, "av01.0.01M.08,mp4a.40.2", 2),
                ("360p-avc1", 360, 640, "avc1.64001e,mp4a.40.2", 1)
            ];

            List<HlsVideoVariant> variants = [];
            for (var i = 0; i < streams.Length; i++)
            {
                var (name, height, width, _, segmentCount) = streams[i];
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
                    width));
            }

            List<HlsAudioRendition> audioRenditions = [];
            if (hasSharedAudio)
                audioRenditions.Add(new HlsAudioRendition(
                    await PublishSourceFileHelper(
                        Path.Combine("video", "audio", "playlist.m3u8"),
                        "#EXTM3U\n#EXT-X-VERSION:7\n#EXT-X-TARGETDURATION:4\n#EXT-X-MAP:URI=\"init_3.mp4\"\n" +
                        "#EXTINF:4.0,\n0.m4s\n#EXTINF:2.0,\n1.m4s\n#EXT-X-ENDLIST\n"),
                    [
                        await PublishSourceFileHelper(Path.Combine("video", "audio", "init_3.mp4"), "initialization section of the audio"),
                        await PublishSourceFileHelper(Path.Combine("video", "audio", "0.m4s"), "segment 0.m4s of the audio"),
                        await PublishSourceFileHelper(Path.Combine("video", "audio", "1.m4s"), "segment 1.m4s of the audio")
                    ]));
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
                audioRenditions.ToArray()));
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
            (int Height, int Width)[]? resolutions = null)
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
                        width));

                videoEncoding = new HlsVideoEncoding(
                    TimeSpan.FromSeconds(12),
                    encodingDirectory,
                    await PublishSourceFileHelper(
                        Path.Combine("video", "master.m3u8"),
                        "#EXTM3U\n" + string.Concat(resolutions.Select(r =>
                            $"#EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION={r.Width}x{r.Height}\n{r.Height}p/playlist.m3u8\n"))),
                    variants.ToArray(),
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

            return await PublishEncodingHelper(videoEncoding);
        }
    }
}
