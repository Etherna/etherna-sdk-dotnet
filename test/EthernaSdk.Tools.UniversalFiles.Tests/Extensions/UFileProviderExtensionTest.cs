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

using Etherna.SwarmSdk;
using Etherna.SwarmSdk.Hashing;
using Etherna.SwarmSdk.Hashing.Postage;
using Etherna.SwarmSdk.Manifest;
using Etherna.SwarmSdk.Models;
using Etherna.SwarmSdk.Stores;
using Moq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Etherna.Sdk.Tools.UniversalFiles.Extensions
{
    public sealed class UFileProviderExtensionTest : IDisposable
    {
        // Consts.
        private const string SwarmFilePath = "videos/720p/segment0.ts";
        private static readonly SwarmReference SwarmFileReference =
            "0000000000000000000000000000000000000000000000000000000000000001";

        // Fields.
        private readonly string directory = Directory.CreateTempSubdirectory("ufile-provider-extension-test-").FullName;
        private readonly UFileProvider uFileProvider = new(new Mock<IHttpClientFactory>().Object);

        // Methods.
        public void Dispose() => Directory.Delete(directory, true);

        // Tests.
        [Fact]
        public async Task BuildFileAsync_BuildsTheFileAtTheUri()
        {
            // Setup.
            var uuri = new BasicUUri(await CreateLocalFileHelper("segment0.ts", 100), UUriKind.LocalAbsolute);

            // Action.
            var file = await uFileProvider.BuildFileAsync(uuri, TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal(100, file.ByteSize);
            Assert.Equal("segment0.ts", file.FileName);
            Assert.Null(file.SwarmReference);
            Assert.Equal(uuri, file.UUri);
        }

        [Fact]
        public async Task BuildFileAsync_LeavesTheFileWithoutReferenceWithoutASwarmAddress()
        {
            // Setup.
            var uuri = new BasicUUri(await CreateLocalFileHelper("segment0.ts", 100), UUriKind.LocalAbsolute);

            // Action.
            var file = await uFileProvider.BuildFileAsync(
                uuri,
                null,
                new MemoryChunkStore(),
                TestContext.Current.CancellationToken);

            // Assert.
            Assert.Null(file.SwarmReference);
        }

        [Fact]
        public async Task BuildFileAsync_ResolvesTheReferenceOfAFileThatIsOnSwarmToo()
        {
            // Setup.
            //the file is read where its uri says, and its reference is resolved at its Swarm address
            var chunkStore = new MemoryChunkStore();
            var swarmAddress = new SwarmAddress(await UploadManifestHelper(chunkStore), SwarmFilePath);
            var uuri = new BasicUUri(await CreateLocalFileHelper("segment0.ts", 100), UUriKind.LocalAbsolute);

            // Action.
            var file = await uFileProvider.BuildFileAsync(uuri, swarmAddress, chunkStore, TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal(100, file.ByteSize);
            Assert.Equal(SwarmFileReference, file.SwarmReference);
            Assert.Equal(uuri, file.UUri);
        }

        [Fact]
        public async Task BuildFileAsync_ThrowsWhenTheFileDoesNotExist()
        {
            // Setup.
            var uuri = new BasicUUri(Path.Combine(directory, "missing.ts"), UUriKind.LocalAbsolute);

            // Assert.
            await Assert.ThrowsAnyAsync<IOException>(() => uFileProvider.BuildFileAsync(
                uuri,
                TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task BuildLocalFileAsync_BuildsTheFileAtAnAbsolutePath()
        {
            // Setup.
            var filePath = await CreateLocalFileHelper("segment0.ts", 100);

            // Action.
            var file = await uFileProvider.BuildLocalFileAsync(filePath, TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal(100, file.ByteSize);
            Assert.Equal("segment0.ts", file.FileName);
            Assert.Null(file.SwarmReference);
            Assert.Equal(new BasicUUri(filePath, UUriKind.LocalAbsolute), file.UUri);
        }

        [Fact]
        public async Task BuildLocalFileAsync_BuildsTheFileAtAPathRelativeToTheCurrentDirectory()
        {
            // Setup.
            var relativePath = Path.GetRelativePath(
                Environment.CurrentDirectory,
                await CreateLocalFileHelper("segment0.ts", 100));

            // Action.
            var file = await uFileProvider.BuildLocalFileAsync(relativePath, TestContext.Current.CancellationToken);

            // Assert.
            //where no relative path leads to the file (another drive) the path stays absolute
            Assert.Equal(100, file.ByteSize);
            Assert.Equal(new BasicUUri(relativePath, UUriKind.Local), file.UUri);
        }

        [Fact]
        public async Task BuildSwarmFileAsync_BuildsTheFileAtTheAddress()
        {
            // Setup.
            var chunkStore = new MemoryChunkStore();
            var swarmAddress = new SwarmAddress(await UploadManifestHelper(chunkStore), SwarmFilePath);
            var swarmUFileProvider = BuildSwarmUFileProviderHelper(chunkStore, 100);

            // Action.
            var file = await swarmUFileProvider.BuildSwarmFileAsync(
                swarmAddress,
                cancellationToken: TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal(100, file.ByteSize);
            Assert.Equal("segment0.ts", file.FileName);
            Assert.Null(file.SwarmReference);
            Assert.Equal(new SwarmUUri(swarmAddress, UUriKind.OnlineAbsolute), file.UUri);
        }

        [Fact]
        public async Task BuildSwarmFileAsync_ResolvesTheReferenceWithAChunkStore()
        {
            // Setup.
            var chunkStore = new MemoryChunkStore();
            var swarmAddress = new SwarmAddress(await UploadManifestHelper(chunkStore), SwarmFilePath);
            var swarmUFileProvider = BuildSwarmUFileProviderHelper(chunkStore, 100);

            // Action.
            var file = await swarmUFileProvider.BuildSwarmFileAsync(
                swarmAddress,
                chunkStore,
                cancellationToken: TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal(SwarmFileReference, file.SwarmReference);
            Assert.Equal(new SwarmUUri(swarmAddress, UUriKind.OnlineAbsolute), file.UUri);
        }

        // Helpers.
        private static UFileProvider BuildSwarmUFileProviderHelper(IReadOnlyChunkStore chunkStore, long fileByteSize)
        {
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
                .ReturnsAsync(new SwarmResponseHeaders(new Dictionary<string, IEnumerable<string>>
                {
                    ["Content-Length"] = [fileByteSize.ToString(CultureInfo.InvariantCulture)]
                }));

            return new UFileProvider(new Mock<IHttpClientFactory>().Object).UseSwarmUFiles(swarmClientMock.Object);
        }

        private async Task<string> CreateLocalFileHelper(string fileName, int byteSize)
        {
            var filePath = Path.Combine(directory, fileName);
            await File.WriteAllBytesAsync(filePath, new byte[byteSize]);
            return filePath;
        }

        private static async Task<SwarmReference> UploadManifestHelper(IChunkStore chunkStore)
        {
            var manifest = new WritableMantarayManifest(
                chunkStore,
                new FakePostageStamper(),
                RedundancyLevel.None,
                false,
                0,
                null);
            manifest.Add(SwarmFilePath, ManifestEntry.NewFile(SwarmFileReference, new Dictionary<string, string>
            {
                [ManifestEntry.FilenameKey] = SwarmFilePath.Split(SwarmAddress.Separator)[^1]
            }));
            return await manifest.GetReferenceAsync(new Hasher());
        }
    }
}
