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
using System.Collections.Generic;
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

        // Static methods.
        /// <summary>
        /// Resolve a path of a manifest to the file that the node gives there, whose content and size are read from it:
        /// as a browser finds it, with the index document of a directory, also the root one of a reference without a
        /// path.
        /// </summary>
        /// <param name="path">The path of the file in its manifest</param>
        /// <param name="manifest">The manifest</param>
        /// <param name="cancellationToken">The cancellation token</param>
        /// <returns>The reference and the metadata of the file</returns>
        /// <exception cref="KeyNotFoundException">The manifest has no file at the path</exception>
        internal static async Task<MantarayResourceInfo> ResolveResourceInfoAsync(
            string path,
            ReferencedMantarayManifest manifest,
            CancellationToken cancellationToken)
        {
            //a client follows the redirect of the node to a directory: here it is resolved in one call
            var resolution = await manifest.GetResourceInfoAsync(
                path,
                new ManifestPathResolver(resolveMetadataDocuments: true, redirectToDirectory: true),
                cancellationToken).ConfigureAwait(false);

            //the node gives the error document in place of a file that it doesn't find
            return resolution.IsFromErrorDoc ?
                throw new KeyNotFoundException($"Can't find a file at '{path}' in manifest {manifest.RootNode.Reference}") :
                resolution.Result;
        }

        // Methods.
        /// <summary>
        /// Try to get the name of the file from its manifest, already open: the nodes that the manifest has read are not
        /// asked again, so the names of many files of the same manifest cost each node once.
        /// </summary>
        /// <param name="manifest">The manifest at the reference of the file address</param>
        /// <param name="cancellationToken">The cancellation token</param>
        /// <returns>The name of the file, null when the manifest gives none</returns>
        /// <exception cref="ArgumentException">The manifest is not the one of the file</exception>
        /// <exception cref="KeyNotFoundException">The manifest has no file at the path of the address</exception>
        public Task<string?> TryGetFileNameAsync(
            ReferencedMantarayManifest manifest,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(manifest);

            //in another manifest the same path can be of another file
            var address = SwarmAddress.FromString(FileUri.ToAbsoluteUri().OriginalUri);
            if (manifest.RootNode.Reference != address.Reference)
                throw new ArgumentException(
                    $"The manifest {manifest.RootNode.Reference} is not the one of the file at {address}",
                    nameof(manifest));

            return TryGetFileNameAsync(address.Path, manifest, cancellationToken);
        }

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

        protected override async Task<string?> TryGetFileNameAsync(
            UUri absoluteUri,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(absoluteUri);

            var address = SwarmAddress.FromString(absoluteUri.OriginalUri);
            return await TryGetFileNameAsync(
                address.Path,
                await ReferencedMantarayManifest.BuildNewAsync(
                    address.Reference,
                    new SwarmClientChunkStore(swarmClient),
                    cancellationToken: cancellationToken).ConfigureAwait(false),
                cancellationToken).ConfigureAwait(false);
        }

        // Helpers.
        private static async Task<string?> TryGetFileNameAsync(
            string path,
            ReferencedMantarayManifest manifest,
            CancellationToken cancellationToken) =>
            (await ResolveResourceInfoAsync(path, manifest, cancellationToken).ConfigureAwait(false))
            .Metadata.GetValueOrDefault(ManifestEntry.FilenameKey);
    }
}