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
using Etherna.SwarmSdk.Models;
using Moq;
using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Xunit;

namespace Etherna.Sdk.Tools.Video.Models
{
    public sealed class ThumbnailFileTest : IDisposable
    {
        // Consts.
        private const string Blurhash = "LEHV6nWB2yk8pyo0adR*.7kCMdnj";

        // Fields.
        private readonly string directory = Directory.CreateTempSubdirectory("thumbnail-file-test-").FullName;
        private readonly UFileProvider uFileProvider = new(new Mock<IHttpClientFactory>().Object);

        // Methods.
        public void Dispose() => Directory.Delete(directory, true);

        // Tests.
        [Fact]
        public async Task BuildNewAsync_KeepsTheDataOfTheImage()
        {
            // Setup.
            var uFile = await BuildImageFileHelper("thumbnail.jpg");

            // Action.
            var thumbnail = await ThumbnailFile.BuildNewAsync(
                uFile,
                Blurhash,
                180,
                ImageType.Jpeg,
                320,
                cancellationToken: TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal(320f / 180, thumbnail.AspectRatio);
            Assert.Equal(Blurhash, thumbnail.Blurhash);
            Assert.Equal(180, thumbnail.Height);
            Assert.Equal(ImageType.Jpeg, thumbnail.ImageType);
            Assert.Null(thumbnail.SwarmReference);
            Assert.Equal(320, thumbnail.Width);
        }

        [Fact]
        public async Task BuildNewAsync_KeepsTheSwarmReferenceWhenGiven()
        {
            // Setup.
            var uFile = await BuildImageFileHelper("thumbnail.jpg");
            var swarmReference = SwarmReference.FromString(new string('7', 64));

            // Action.
            var thumbnail = await ThumbnailFile.BuildNewAsync(
                uFile,
                Blurhash,
                180,
                ImageType.Jpeg,
                320,
                swarmReference,
                cancellationToken: TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal(swarmReference, thumbnail.SwarmReference);
        }

        [Fact]
        public async Task BuildNewAsync_ReadsSizeAndNameOfTheFile()
        {
            // Setup.
            var uFile = await BuildImageFileHelper("thumbnail.jpg", [1, 2, 3, 4, 5]);

            // Action.
            var thumbnail = await ThumbnailFile.BuildNewAsync(
                uFile,
                Blurhash,
                180,
                ImageType.Jpeg,
                320,
                cancellationToken: TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal(5, thumbnail.ByteSize);
            Assert.Equal("thumbnail.jpg", thumbnail.FileName);
            Assert.Equal(uFile.FileUri, thumbnail.UUri);
        }

        [Fact]
        public async Task BuildNewAsync_ThrowsWhenTheFileDoesNotExist()
        {
            // Setup.
            var uFile = uFileProvider.BuildNewUFile(
                new BasicUUri(Path.Combine(directory, "missing.jpg"), UUriKind.LocalAbsolute));

            // Assert.
            await Assert.ThrowsAnyAsync<IOException>(
                () => ThumbnailFile.BuildNewAsync(
                    uFile,
                    Blurhash,
                    180,
                    ImageType.Jpeg,
                    320,
                    cancellationToken: TestContext.Current.CancellationToken));
        }

        [Theory]
        [InlineData(0, 320)]
        [InlineData(-1, 320)]
        [InlineData(180, 0)]
        [InlineData(180, -1)]
        public async Task BuildNewAsync_ThrowsWithASizeThatIsNotPositive(int height, int width)
        {
            // Setup.
            var uFile = await BuildImageFileHelper("thumbnail.jpg");

            // Assert.
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => ThumbnailFile.BuildNewAsync(
                    uFile,
                    Blurhash,
                    height,
                    ImageType.Jpeg,
                    width,
                    cancellationToken: TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task BuildNewAsync_ThrowsWithoutTheBlurhash()
        {
            // Setup.
            var uFile = await BuildImageFileHelper("thumbnail.jpg");

            // Assert.
            await Assert.ThrowsAsync<ArgumentNullException>(
                () => ThumbnailFile.BuildNewAsync(
                    uFile,
                    null!,
                    180,
                    ImageType.Jpeg,
                    320,
                    cancellationToken: TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task BuildNewAsync_ThrowsWithoutTheFile()
        {
            // Assert.
            await Assert.ThrowsAsync<ArgumentNullException>(
                () => ThumbnailFile.BuildNewAsync(
                    null!,
                    Blurhash,
                    180,
                    ImageType.Jpeg,
                    320,
                    cancellationToken: TestContext.Current.CancellationToken));
        }

        // Helpers.
        //the builder decodes no image: any content is a file to it
        private async Task<BasicUFile> BuildImageFileHelper(string fileName, byte[]? content = null)
        {
            var filePath = Path.Combine(directory, fileName);
            await File.WriteAllBytesAsync(
                filePath,
                content ?? [0],
                TestContext.Current.CancellationToken);
            return uFileProvider.BuildNewUFile(new BasicUUri(filePath, UUriKind.LocalAbsolute));
        }
    }
}
