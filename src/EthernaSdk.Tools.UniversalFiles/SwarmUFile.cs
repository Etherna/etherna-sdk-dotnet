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
using Etherna.SwarmSdk.Manifest;
using Etherna.SwarmSdk.Models;
using Etherna.SwarmSdk.Stores;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.UniversalFiles
{
    public class SwarmUFile(
        ISwarmClient swarmClient,
        UUri fileUri,
        ILogger? logger = null)
        : UFile(fileUri)
    {
        // Fields.
        private readonly ILogger logger = logger ?? NullLogger.Instance;

        // Protected methods.
        [SuppressMessage("Design", "CA1031:Do not catch general exception types")]
        protected override async Task<(bool Result, (byte[] ByteArray, Encoding? Encoding)? ContentCache)> ExistsAsync(
            UUri absoluteUri,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(absoluteUri);
            
            if (absoluteUri.UriKind != UUriKind.OnlineAbsolute)
                throw new InvalidOperationException(
                    "Invalid online absolute uri kind. It can't be casted to SwarmAddress");

            // Try to get file head.
            try
            {
                var headers = await swarmClient.TryGetFileHeadersAsync(
                    absoluteUri.OriginalUri,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                if (headers is null)
                    return (false, null);
            }
            catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                //a request canceled by the caller is not a failed one: the cancellation propagates
                logger.SwarmFileHeadersRequestFailed(absoluteUri.OriginalUri, e);
                return (false, null);
            }
            
            return (true, null);
        }

        protected override async Task<(long Result, (byte[] ByteArray, Encoding? Encoding)? ContentCache)> GetByteSizeAsync(
            UUri absoluteUri,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(absoluteUri);
            
            // The node answers no headers for a file it doesn't find, and headers without a length for one it can't size.
            var headers = await swarmClient.TryGetFileHeadersAsync(
                    SwarmAddress.FromString(absoluteUri.OriginalUri),
                    cancellationToken: cancellationToken).ConfigureAwait(false) ??
                throw new IOException($"Can't retrieve Swarm file at {absoluteUri.OriginalUri}");
            if (headers.ContentLength is null)
                throw new InvalidOperationException($"The node declares no length for Swarm file {absoluteUri.OriginalUri}");
            return (headers.ContentLength.Value, null);
        }

        protected override async Task<(byte[] ByteArray, Encoding? Encoding)> ReadToByteArrayAsync(
            UUri absoluteUri,
            CancellationToken cancellationToken)
        {
            var (contentStream, encoding) = await ReadToStreamAsync(absoluteUri, cancellationToken).ConfigureAwait(false);
            
            // Copy stream to memory stream. The content stream is released also when the copy fails, or is canceled.
            await using (contentStream.ConfigureAwait(false))
            {
                var memoryStream = new MemoryStream();
                await using (memoryStream.ConfigureAwait(false))
                {
                    await contentStream.CopyToAsync(memoryStream, cancellationToken).ConfigureAwait(false);
                    return (memoryStream.ToArray(), encoding);
                }
            }
        }

        protected override async Task<(Stream Stream, Encoding? Encoding)> ReadToStreamAsync(
            UUri absoluteUri,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(absoluteUri);
            
            var result = await swarmClient.GetFileAsync(
                absoluteUri.OriginalUri,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            
            // Try to extract the encoding from the Content-Type header.
            Encoding? contentEncoding = null;
            if (result.Headers.ContentType?.CharSet != null)
            {
                try { contentEncoding = Encoding.GetEncoding(result.Headers.ContentType.CharSet); }
                catch (ArgumentException) { }
            }
            
            return (result.Stream, contentEncoding);
        }

        protected override Task<string?> TryGetFileNameAsync(
            UUri absoluteUri,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(absoluteUri);

            return SwarmAddressResolver.TryGetFileNameAsync(
                SwarmAddress.FromString(absoluteUri.OriginalUri),
                new SwarmClientChunkStore(swarmClient),
                cancellationToken: cancellationToken);
        }
    }
}