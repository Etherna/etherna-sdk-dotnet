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
    public sealed class UFileProviderTest : IDisposable
    {
        // Classes.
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

        /// <summary>
        /// A content read a few bytes at a time, that tells before each read how many it has already given
        /// </summary>
        private sealed class ObservedStream(byte[] content, Action<long> onRead)
            : MemoryStream(content)
        {
            // Consts.
            public const int ReadSize = 10;

            // Methods.
            public override ValueTask<int> ReadAsync(
                Memory<byte> buffer,
                CancellationToken cancellationToken = default)
            {
                onRead(Position);
                return base.ReadAsync(buffer[..ReadSize], cancellationToken);
            }
        }

        /// <summary>
        /// Records the progress when it is reported, while <see cref="Progress{T}"/> does it later
        /// </summary>
        private sealed class RecordingProgress : IProgress<long>
        {
            // Properties.
            public List<long> Values { get; } = [];

            // Methods.
            public void Report(long value) => Values.Add(value);
        }

        // Fields.
        private readonly string directory = Directory.CreateTempSubdirectory("ufile-provider-test-").FullName;
        private readonly UFileProvider uFileProvider = new(new Mock<IHttpClientFactory>().Object);

        // Methods.
        public void Dispose() => Directory.Delete(directory, true);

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
            Directory.Delete(Path.GetDirectoryName(localFilePath)!);
        }

        [Fact]
        public async Task ToLocalUFileAsync_GivesTheNameToTheCopyOnceItIsComplete()
        {
            // Setup.
            //a file that was there, and what a process that ended halfway left of a copy
            var content = Enumerable.Range(0, 35).Select(i => (byte)i).ToArray();
            var localFilePath = Path.Combine(directory, "video.mp4");
            await File.WriteAllTextAsync(localFilePath, "the file before", TestContext.Current.CancellationToken);
            await File.WriteAllBytesAsync(
                localFilePath + UFileProvider.PartialFileExtension,
                new byte[100],
                TestContext.Current.CancellationToken);
            List<string> localContents = [];
            await using var stream = new ObservedStream(content, _ => localContents.Add(File.ReadAllText(localFilePath)));
            var progress = new RecordingProgress();

            // Action.
            var localUFile = await uFileProvider.ToLocalUFileAsync(
                new NamedUFile(null, stream),
                outputUUri: new BasicUUri(localFilePath, UUriKind.LocalAbsolute),
                progress: progress,
                cancellationToken: TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal(localFilePath, localUFile.FileUri.OriginalUri);
            Assert.Equal(content, await File.ReadAllBytesAsync(localFilePath, TestContext.Current.CancellationToken));
            Assert.Equal([localFilePath], Directory.GetFiles(directory));
            Assert.Equal(5, localContents.Count); //up to the read that finds the end
            Assert.All(localContents, localContent => Assert.Equal("the file before", localContent));
            Assert.Equal([10, 20, 30, 35], progress.Values);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ToLocalUFileAsync_LeavesTheFileThatWasThereWhenTheCopyFails(bool isCanceled)
        {
            // Setup.
            var localFilePath = Path.Combine(directory, "video.mp4");
            await File.WriteAllTextAsync(localFilePath, "the file before", TestContext.Current.CancellationToken);
            using var cancellationTokenSource = new CancellationTokenSource();
            await using var stream = new ObservedStream(new byte[100], givenByteSize =>
            {
                if (givenByteSize < 50)
                    return;
                if (!isCanceled)
                    throw new IOException("The connection is lost");
                cancellationTokenSource.Cancel();
            });

            // Action.
            var exception = await Record.ExceptionAsync(() => uFileProvider.ToLocalUFileAsync(
                new NamedUFile(null, stream),
                outputUUri: new BasicUUri(localFilePath, UUriKind.LocalAbsolute),
                cancellationToken: cancellationTokenSource.Token));

            // Assert.
            if (isCanceled)
                Assert.IsAssignableFrom<OperationCanceledException>(exception);
            else
                Assert.IsType<IOException>(exception);
            Assert.Equal([localFilePath], Directory.GetFiles(directory));
            Assert.Equal("the file before", await File.ReadAllTextAsync(localFilePath, TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task ToLocalUFileAsync_LeavesNoTemporaryDirectoryWhenTheCopyFails()
        {
            // Setup.
            //without an output uri, the copy is in a new temporary directory
            var directoriesBefore = Directory.GetDirectories(Path.GetTempPath());
            string? temporaryDirectory = null;
            await using var stream = new ObservedStream(new byte[100], _ =>
            {
                temporaryDirectory = Directory.GetDirectories(Path.GetTempPath())
                    .Except(directoriesBefore)
                    .Single(d => File.Exists(Path.Combine(d, UFileProvider.PartialFileExtension)));
                throw new IOException("The connection is lost");
            });

            // Action.
            await Assert.ThrowsAsync<IOException>(() => uFileProvider.ToLocalUFileAsync(
                new NamedUFile("video.mp4", stream),
                cancellationToken: TestContext.Current.CancellationToken));

            // Assert.
            Assert.NotNull(temporaryDirectory);
            Assert.False(Directory.Exists(temporaryDirectory));
        }

        [Fact]
        public async Task ToLocalUFileAsync_KeepsANameAsLongAsTheSystemTakes()
        {
            // Setup.
            var fileName = new string('a', 251) + ".mp4";

            // Action.
            var localUFile = await uFileProvider.ToLocalUFileAsync(
                new NamedUFile(fileName, new MemoryStream([1, 2, 3])),
                cancellationToken: TestContext.Current.CancellationToken);

            // Assert.
            var localFilePath = localUFile.FileUri.OriginalUri;
            Assert.Equal(fileName, Path.GetFileName(localFilePath));
            Directory.Delete(Path.GetDirectoryName(localFilePath)!, true);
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
