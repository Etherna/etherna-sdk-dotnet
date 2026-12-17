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

using Etherna.Sdk.Tools.UniversalFiles.Extensions;
using Etherna.SwarmSdk;
using Etherna.SwarmSdk.Exceptions;
using Etherna.SwarmSdk.Models;
using Microsoft.Extensions.Logging;
using Moq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Etherna.Sdk.Tools.UniversalFiles
{
    public class UFileProviderTest
    {
        // Classes.
        /// <summary>
        /// A content whose copy is canceled as it starts, once its output is open
        /// </summary>
        private sealed class CanceledCopyStream(Action onCopyStarted)
            : MemoryStream(new byte[100])
        {
            public override ValueTask<int> ReadAsync(
                Memory<byte> buffer,
                CancellationToken cancellationToken = default)
            {
                onCopyStarted();
                return base.ReadAsync(buffer, cancellationToken);
            }
        }

        /// <summary>
        /// A file with the name and the content it is given
        /// </summary>
        private sealed class NamedUFile(string? fileName, Stream content)
            : UFile(new BasicUUri("https://files.test/file"))
        {
            protected override Task<(bool Result, (byte[] ByteArray, Encoding? Encoding)? ContentCache)> ExistsAsync(
                UUri absoluteUri,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException();

            protected override Task<(long Result, (byte[] ByteArray, Encoding? Encoding)? ContentCache)> GetByteSizeAsync(
                UUri absoluteUri,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException();

            protected override Task<(byte[] ByteArray, Encoding? Encoding)> ReadToByteArrayAsync(
                UUri absoluteUri,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException();

            protected override Task<(Stream Stream, Encoding? Encoding)> ReadToStreamAsync(
                UUri absoluteUri,
                CancellationToken cancellationToken) =>
                Task.FromResult<(Stream, Encoding?)>((content, null));

            protected override Task<string?> TryGetFileNameAsync(
                UUri absoluteUri,
                CancellationToken cancellationToken) =>
                Task.FromResult(fileName);
        }

        // Tests.
        [Fact]
        public async Task BuildNewUFile_SharesItsLoggerWithSwarmUFiles()
        {
            // Setup.
            var logger = new RecordingLogger<UFileProvider>();
            var headersFailure = new SwarmSdkApiException(
                "Service Unavailable",
                503,
                null,
                new Dictionary<string, IEnumerable<string>>(),
                null);
            var swarmClientMock = new Mock<ISwarmClient>();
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
                .ThrowsAsync(headersFailure);
            var swarmFileAddress = SwarmAddress.FromString($"{new string('a', 64)}/video.mp4");

            var uFileProvider = new UFileProvider(new Mock<IHttpClientFactory>().Object, logger)
                .UseSwarmUFiles(swarmClientMock.Object);

            // Action.
            var exists = await uFileProvider.BuildNewUFile(new SwarmUUri(swarmFileAddress)).ExistsAsync(
                cancellationToken: TestContext.Current.CancellationToken);

            // Assert.
            Assert.False(exists);
            var logEvent = Assert.Single(logger.Events);
            Assert.Equal((LogLevel.Warning, "SwarmFileHeadersRequestFailed"), (logEvent.Level, logEvent.Name));
            Assert.Same(headersFailure, logEvent.Exception);
            Assert.Contains(swarmFileAddress.ToString(), logEvent.Message, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("")]
        [InlineData(".")]
        [InlineData("..")]
        public async Task ToLocalUFileAsync_CopiesToATemporaryFileWhenTheNameIsADirectory(string fileName)
        {
            // Setup.
            var uFileProvider = new UFileProvider(new Mock<IHttpClientFactory>().Object);

            // Action.
            var localUFile = await uFileProvider.ToLocalUFileAsync(
                new NamedUFile(fileName, new MemoryStream([1, 2, 3])),
                cancellationToken: TestContext.Current.CancellationToken);

            // Assert.
            var localFilePath = localUFile.FileUri.OriginalUri;
            try
            {
                Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(localFilePath, TestContext.Current.CancellationToken));
            }
            finally
            {
                File.Delete(localFilePath);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ToLocalUFileAsync_LeavesNoFileWhenTheCopyIsCanceled(bool hasOutputUri)
        {
            // Setup.
            var fileName = Path.GetRandomFileName();
            var localFilePath = hasOutputUri ? Path.Combine(Path.GetTempPath(), fileName) : null;
            using var cancellationTokenSource = new CancellationTokenSource();
            await using var content = new CanceledCopyStream(() =>
            {
                //without an output uri, the copy is in a new temporary directory, under the name of the file
                localFilePath ??= Directory.EnumerateDirectories(Path.GetTempPath())
                    .Select(directory => Path.Combine(directory, fileName))
                    .Single(File.Exists);
                cancellationTokenSource.Cancel();
            });
            var uFileProvider = new UFileProvider(new Mock<IHttpClientFactory>().Object);

            // Action.
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => uFileProvider.ToLocalUFileAsync(
                new NamedUFile(fileName, content),
                outputUUri: hasOutputUri ? new BasicUUri(localFilePath!, UUriKind.LocalAbsolute) : null,
                cancellationToken: cancellationTokenSource.Token));

            // Assert.
            Assert.NotNull(localFilePath);
            Assert.False(File.Exists(localFilePath));
            if (!hasOutputUri)
                Assert.False(Directory.Exists(Path.GetDirectoryName(localFilePath)));
        }

        [Fact]
        public async Task ToLocalUFileAsync_LogsTheLocalCopy()
        {
            // Setup.
            var logger = new RecordingLogger<UFileProvider>();
            var swarmClientMock = new Mock<ISwarmClient>();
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
                .ReturnsAsync(() => new FileResponse(
                    new SwarmResponseHeaders(new Dictionary<string, IEnumerable<string>>()),
                    new MemoryStream([1, 2, 3])));
            var swarmFileAddress = SwarmAddress.FromString($"{new string('a', 64)}/video.mp4");
            var localFilePath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

            var uFileProvider = new UFileProvider(new Mock<IHttpClientFactory>().Object, logger)
                .UseSwarmUFiles(swarmClientMock.Object);

            try
            {
                // Action.
                await uFileProvider.ToLocalUFileAsync(
                    uFileProvider.BuildNewUFile(new SwarmUUri(swarmFileAddress)),
                    outputUUri: new BasicUUri(localFilePath, UUriKind.LocalAbsolute),
                    cancellationToken: TestContext.Current.CancellationToken);

                // Assert.
                Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(localFilePath, TestContext.Current.CancellationToken));
                var logEvent = Assert.Single(logger.Events);
                Assert.Equal((LogLevel.Debug, "UFileCopiedToLocalFile"), (logEvent.Level, logEvent.Name));
                Assert.Contains(swarmFileAddress.ToString(), logEvent.Message, StringComparison.Ordinal);
                Assert.Contains(localFilePath, logEvent.Message, StringComparison.Ordinal);
            }
            finally
            {
                File.Delete(localFilePath);
            }
        }

        [Fact]
        public async Task ToLocalUFileAsync_ReplacesTheCharactersAFileNameCantHave()
        {
            // Setup.
            var fileName = Path.GetRandomFileName();
            var uFileProvider = new UFileProvider(new Mock<IHttpClientFactory>().Object);

            // Action.
            var localUFile = await uFileProvider.ToLocalUFileAsync(
                new NamedUFile($"../{fileName}", new MemoryStream([1, 2, 3])),
                cancellationToken: TestContext.Current.CancellationToken);

            // Assert.
            //the copy stays in its own directory
            var localFilePath = localUFile.FileUri.OriginalUri;
            try
            {
                Assert.Equal($".._{fileName}", Path.GetFileName(localFilePath));
                Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(localFilePath, TestContext.Current.CancellationToken));
            }
            finally
            {
                File.Delete(localFilePath);
            }
            Directory.Delete(Path.GetDirectoryName(localFilePath)!);
        }
    }
}
