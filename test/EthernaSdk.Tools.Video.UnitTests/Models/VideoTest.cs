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
using Moq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Xunit;

namespace Etherna.Sdk.Tools.Video.Models
{
    public sealed class VideoTest : IDisposable
    {
        // Fields.
        private readonly string directory = Directory.CreateTempSubdirectory("video-test-").FullName;
        private readonly UFileProvider uFileProvider = new(new Mock<IHttpClientFactory>().Object);

        // Methods.
        public void Dispose() => Directory.Delete(directory, true);

        // Tests.
        [Fact]
        public async Task AspectRatio_IsNullForAContentWithTheAudioAlone()
        {
            // Setup.
            var thumbnail = await BuildThumbnailFileHelper("cover.jpg", 480, 480);
            var videoEncoding = new HlsVideoEncoding(
                TimeSpan.FromSeconds(12),
                directory,
                await BuildFileHelper("master.m3u8"),
                [],
                [new HlsAudioVariant(await BuildFileHelper("audio.m3u8"), [await BuildFileHelper("audio.m4s")], "mp4a.40.2")],
                [],
                []);

            // Action.
            var video = new Video("Title", "Description", false, [], [thumbnail], videoEncoding);

            // Assert.
            //the aspect ratio is the one of the video, which the content doesn't have
            Assert.True(video.IsAudioOnly);
            Assert.Null(video.AspectRatio);
        }

        [Fact]
        public async Task AspectRatio_IsTheOneOfTheWidestVariant()
        {
            // Setup.
            var thumbnail = await BuildThumbnailFileHelper("thumb.jpg", 320, 180);
            var videoEncoding = await BuildMp4VideoEncodingHelper([(360, 640), (720, 1280), (480, 852)]);

            // Action.
            var video = new Video("Title", "Description", false, [], [thumbnail], videoEncoding);

            // Assert.
            Assert.False(video.IsAudioOnly);
            Assert.Equal(1280f / 720, video.AspectRatio);
        }

        [Fact]
        public async Task Constructor_KeepsTheGivenData()
        {
            // Setup.
            var subtitle = await SubtitleFile.BuildNewAsync(
                uFileProvider.BuildNewUFile(new BasicUUri(await CreateFileHelper("en.vtt"), UUriKind.LocalAbsolute)),
                "English",
                "en",
                cancellationToken: TestContext.Current.CancellationToken);
            var thumbnail = await BuildThumbnailFileHelper("thumb.jpg", 320, 180);
            var videoEncoding = await BuildMp4VideoEncodingHelper([(720, 1280)]);

            // Action.
            var video = new Video("Title", "Description", false, [subtitle], [thumbnail], videoEncoding);

            // Assert.
            Assert.Equal("Description", video.Description);
            Assert.Equal([subtitle], video.SubtitleFiles);
            Assert.Equal([thumbnail], video.ThumbnailFiles);
            Assert.Equal("Title", video.Title);
            Assert.Same(videoEncoding, video.VideoEncoding);
        }

        [Fact]
        public async Task Constructor_ThrowsWithoutThumbnails()
        {
            // Setup.
            var videoEncoding = await BuildMp4VideoEncodingHelper([(720, 1280)]);

            // Assert.
            Assert.Throws<ArgumentException>(() => new Video("Title", "Description", false, [], [], videoEncoding));
            Assert.Throws<ArgumentNullException>(() => new Video("Title", "Description", false, [], null!, videoEncoding));
        }

        [Fact]
        public async Task Constructor_ThrowsWithoutVideoEncoding()
        {
            // Setup.
            var thumbnail = await BuildThumbnailFileHelper("thumb.jpg", 320, 180);

            // Assert.
            Assert.Throws<ArgumentNullException>(() => new Video("Title", "Description", false, [], [thumbnail], null!));
        }

        [Fact]
        public async Task Duration_IsTheOneOfTheEncoding()
        {
            // Setup.
            var thumbnail = await BuildThumbnailFileHelper("thumb.jpg", 320, 180);
            var videoEncoding = await BuildMp4VideoEncodingHelper([(720, 1280)], TimeSpan.FromSeconds(42));

            // Action.
            var video = new Video("Title", "Description", false, [], [thumbnail], videoEncoding);

            // Assert.
            Assert.Equal(TimeSpan.FromSeconds(42), video.Duration);
        }

        [Fact]
        public async Task ThumbnailAspectRatio_IsTheOneOfTheWidestThumbnail()
        {
            // Setup.
            //the ratio of the thumbnails is not the one of the video, and the smaller image rounds it more
            var smallThumbnail = await BuildThumbnailFileHelper("small.jpg", 480, 361);
            var wideThumbnail = await BuildThumbnailFileHelper("wide.jpg", 1280, 960);
            var videoEncoding = await BuildMp4VideoEncodingHelper([(720, 1280)]);

            // Action.
            var video = new Video("Title", "Description", false, [], [smallThumbnail, wideThumbnail], videoEncoding);

            // Assert.
            Assert.Equal(1280f / 960, video.ThumbnailAspectRatio);
        }

        [Fact]
        public async Task ThumbnailBlurhash_IsTheOneOfTheFirstThumbnail()
        {
            // Setup.
            var firstThumbnail = await BuildThumbnailFileHelper("first.jpg", 640, 360, "LEHV6nWB2yk8pyo0adR*.7kCMdnj");
            var secondThumbnail = await BuildThumbnailFileHelper("second.jpg", 360, 640, "LKO2?U%2Tw=w]~RBVZRi};RPxuwH");
            var videoEncoding = await BuildMp4VideoEncodingHelper([(720, 1280)]);

            // Action.
            var video = new Video("Title", "Description", false, [], [firstThumbnail, secondThumbnail], videoEncoding);

            // Assert.
            Assert.Equal("LEHV6nWB2yk8pyo0adR*.7kCMdnj", video.ThumbnailBlurhash);
        }

        // Helpers.
        private async Task<FileBase> BuildFileHelper(string fileName) =>
            await uFileProvider.BuildLocalFileAsync(await CreateFileHelper(fileName));

        private async Task<Mp4VideoEncoding> BuildMp4VideoEncodingHelper(
            IEnumerable<(int Height, int Width)> resolutions,
            TimeSpan? duration = null)
        {
            List<SingleFileVideoVariant> variants = [];
            foreach (var (height, width) in resolutions)
                variants.Add(new SingleFileVideoVariant(await BuildFileHelper($"{height}.mp4"), height, width));

            return new Mp4VideoEncoding(duration ?? TimeSpan.FromSeconds(12), directory, variants.ToArray());
        }

        //the model decodes no image: any content is a thumbnail to it
        private async Task<ThumbnailFile> BuildThumbnailFileHelper(
            string fileName,
            int width,
            int height,
            string blurhash = "LEHV6nWB2yk8pyo0adR*.7kCMdnj") =>
            await ThumbnailFile.BuildNewAsync(
                uFileProvider.BuildNewUFile(new BasicUUri(await CreateFileHelper(fileName), UUriKind.LocalAbsolute)),
                blurhash,
                height,
                ImageType.Jpeg,
                width);

        private async Task<string> CreateFileHelper(string fileName)
        {
            var filePath = Path.Combine(directory, fileName);
            await File.WriteAllBytesAsync(filePath, [0]);
            return filePath;
        }
    }
}
