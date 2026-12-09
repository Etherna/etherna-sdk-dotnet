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
using Etherna.SwarmSdk.Models;
using Moq;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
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
        private readonly string directory = Directory.CreateTempSubdirectory("video-mapping-service-test-").FullName;
        private readonly UFileProvider uFileProvider = new(new Mock<IHttpClientFactory>().Object);
        private readonly VideoMappingService videoMappingService = new();

        // Methods.
        public void Dispose() => Directory.Delete(directory, true);

        // Tests.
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

            return new HlsVideoEncoding(duration ?? TimeSpan.FromSeconds(12), encodingDirectory, masterFile, variants);
        }

        private static SwarmReference BuildReferenceHelper(int seed) =>
            SwarmReference.FromString(seed.ToString("x64", CultureInfo.InvariantCulture));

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
    }
}
