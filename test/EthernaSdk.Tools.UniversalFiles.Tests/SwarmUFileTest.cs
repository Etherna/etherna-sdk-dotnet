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
using Etherna.SwarmSdk.Models;
using Moq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Etherna.Sdk.Tools.UniversalFiles
{
    public class SwarmUFileTest
    {
        // Fields.
        private static readonly SwarmAddress FileAddress = SwarmAddress.FromString($"{new string('a', 64)}/video.mp4");

        // Classes.
        /// <summary>
        /// The content of a file whose read is canceled as it arrives
        /// </summary>
        private sealed class CanceledContentStream(CancellationTokenSource cancellationTokenSource)
            : MemoryStream(new byte[100])
        {
            public bool IsDisposed { get; private set; }

            public override async ValueTask<int> ReadAsync(
                Memory<byte> buffer,
                CancellationToken cancellationToken = default)
            {
                await cancellationTokenSource.CancelAsync();
                return await base.ReadAsync(buffer, cancellationToken);
            }

            protected override void Dispose(bool disposing)
            {
                IsDisposed = true;
                base.Dispose(disposing);
            }
        }

        // Tests.
        [Fact]
        public async Task ExistsAsync_PropagatesTheCancellationOfTheCaller()
        {
            // Setup.
            var swarmUFile = new SwarmUFile(
                BuildSwarmClientHelper(new SwarmResponseHeaders(new Dictionary<string, IEnumerable<string>>())),
                new SwarmUUri(FileAddress));

            // Action and assert.
            //a canceled request is not a file the node doesn't find
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => swarmUFile.ExistsAsync(cancellationToken: new CancellationToken(true)));
        }

        [Fact]
        public async Task GetByteSizeAsync_ThrowsInvalidOperationExceptionForAFileWithNoDeclaredLength()
        {
            // Setup.
            var swarmUFile = new SwarmUFile(
                BuildSwarmClientHelper(new SwarmResponseHeaders(new Dictionary<string, IEnumerable<string>>
                {
                    ["Content-Type"] = ["video/mp4"]
                })),
                new SwarmUUri(FileAddress));

            // Action.
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => swarmUFile.GetByteSizeAsync(
                cancellationToken: TestContext.Current.CancellationToken));

            // Assert.
            Assert.Contains(FileAddress.ToString(), exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task GetByteSizeAsync_ThrowsIOExceptionForAFileTheNodeDoesNotFind()
        {
            // Setup.
            var swarmUFile = new SwarmUFile(
                BuildSwarmClientHelper(null),
                new SwarmUUri(FileAddress));

            // Action.
            var exception = await Assert.ThrowsAsync<IOException>(() => swarmUFile.GetByteSizeAsync(
                cancellationToken: TestContext.Current.CancellationToken));

            // Assert.
            Assert.Contains(FileAddress.ToString(), exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task ReadToByteArrayAsync_ReleasesTheContentWhenTheReadIsCanceled()
        {
            // Setup.
            using var cancellationTokenSource = new CancellationTokenSource();
            await using var content = new CanceledContentStream(cancellationTokenSource);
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
                .ReturnsAsync(new FileResponse(
                    new SwarmResponseHeaders(new Dictionary<string, IEnumerable<string>>()),
                    content));
            var swarmUFile = new SwarmUFile(swarmClientMock.Object, new SwarmUUri(FileAddress));

            // Action.
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => swarmUFile.ReadToByteArrayAsync(cancellationToken: cancellationTokenSource.Token));

            // Assert.
            //the content holds the connection to the node
            Assert.True(content.IsDisposed);
        }

        // Helpers.
        private static ISwarmClient BuildSwarmClientHelper(SwarmResponseHeaders? fileHeaders)
        {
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
                .Returns(new InvocationFunc(invocation =>
                {
                    //as the client, it sends no canceled request
                    var cancellationToken = (CancellationToken)invocation.Arguments[^1]!;
                    return cancellationToken.IsCancellationRequested ?
                        Task.FromCanceled<SwarmResponseHeaders?>(cancellationToken) :
                        Task.FromResult(fileHeaders);
                }));
            return swarmClientMock.Object;
        }
    }
}
