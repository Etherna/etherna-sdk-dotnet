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
using Etherna.SwarmSdk.Manifest;
using Etherna.SwarmSdk.Models;
using Etherna.SwarmSdk.Stores;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.UniversalFiles.Extensions
{
    public static class UFileProviderExtension
    {
        /// <summary>
        /// Build a file from its uri.
        /// </summary>
        /// <param name="fileProvider">The file provider</param>
        /// <param name="uuri">The uri of the file</param>
        /// <param name="cancellationToken">The cancellation token</param>
        /// <returns>The file, without a reference on Swarm</returns>
        public static async Task<FileBase> BuildFileAsync(
            this IUFileProvider fileProvider,
            UUri uuri,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(fileProvider);

            return await FileBase.BuildFromUFileAsync(
                fileProvider.BuildNewUFile(uuri),
                cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Build a file from its uri. When the file is on Swarm too, at the given address, its reference is resolved
        /// there and set on the file, so that an upload knows it as already on Swarm.
        /// </summary>
        /// <param name="fileProvider">The file provider</param>
        /// <param name="uuri">The uri of the file</param>
        /// <param name="swarmAddress">The address of the file on Swarm, null when it isn't there</param>
        /// <param name="chunkStore">The chunk store resolving the reference of the address</param>
        /// <param name="cancellationToken">The cancellation token</param>
        /// <returns>The file, with its reference on Swarm when it has an address there</returns>
        public static async Task<FileBase> BuildFileAsync(
            this IUFileProvider fileProvider,
            UUri uuri,
            SwarmAddress? swarmAddress,
            IReadOnlyChunkStore chunkStore,
            CancellationToken cancellationToken = default)
        {
            return swarmAddress is null ?
                await fileProvider.BuildFileAsync(uuri, cancellationToken).ConfigureAwait(false) :
                await fileProvider.BuildFileAsync(
                    uuri,
                    swarmAddress.Value.Path,
                    await ReferencedMantarayManifest.BuildNewAsync(
                        swarmAddress.Value.Reference,
                        chunkStore,
                        cancellationToken: cancellationToken).ConfigureAwait(false),
                    cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Build a file from its uri, and from its path in a manifest, where its reference is resolved. The manifest
        /// keeps its nodes: the files built with the same one, also at the same time, read each node once.
        /// </summary>
        /// <param name="fileProvider">The file provider</param>
        /// <param name="uuri">The uri of the file</param>
        /// <param name="manifestPath">The path of the file in the manifest</param>
        /// <param name="manifest">The manifest. For a file read from Swarm, the one of its uri</param>
        /// <param name="cancellationToken">The cancellation token</param>
        /// <returns>The file, with its reference on Swarm</returns>
        /// <exception cref="ArgumentException">The file is read from Swarm, in another manifest</exception>
        public static async Task<FileBase> BuildFileAsync(
            this IUFileProvider fileProvider,
            UUri uuri,
            string manifestPath,
            ReferencedMantarayManifest manifest,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(fileProvider);
            ArgumentNullException.ThrowIfNull(manifest);
            ArgumentNullException.ThrowIfNull(uuri);

            var uFile = fileProvider.BuildNewUFile(uuri);
            var byteSize = await uFile.GetByteSizeAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            var fileName = (uFile is SwarmUFile swarmUFile ?
                await swarmUFile.TryGetFileNameAsync(manifest, cancellationToken).ConfigureAwait(false) :
                await uFile.TryGetFileNameAsync(cancellationToken: cancellationToken).ConfigureAwait(false)) ??
                throw new InvalidOperationException($"Can't get file name from {uuri.OriginalUri}");
            var resourceInfo = await SwarmUFile.ResolveResourceInfoAsync(
                manifestPath,
                manifest,
                cancellationToken).ConfigureAwait(false);

            return new FileBase(byteSize, fileName, uFile, resourceInfo.Reference);
        }

        /// <summary>
        /// Build a file from its local path.
        /// </summary>
        /// <param name="fileProvider">The file provider</param>
        /// <param name="path">The path of the file, absolute or relative to the current directory</param>
        /// <param name="cancellationToken">The cancellation token</param>
        /// <returns>The file, without a reference on Swarm</returns>
        public static Task<FileBase> BuildLocalFileAsync(
            this IUFileProvider fileProvider,
            string path,
            CancellationToken cancellationToken = default) =>
            fileProvider.BuildFileAsync(new BasicUUri(path, UUriKind.Local), cancellationToken);

        public static SwarmUFile BuildNewUFile(
            this IUFileProvider fileProvider,
            SwarmUUri uuri)
        {
            ArgumentNullException.ThrowIfNull(fileProvider);
            return (SwarmUFile)fileProvider.BuildNewUFile(uuri);
        }

        /// <summary>
        /// Build a file on Swarm from its address, read through the Swarm files of the provider. When a chunk store
        /// is given, the reference of the file is resolved and set on it, so that an upload knows it as already
        /// on Swarm.
        /// </summary>
        /// <param name="fileProvider">The file provider, with the Swarm files registered</param>
        /// <param name="swarmAddress">The address of the file</param>
        /// <param name="chunkStore">The chunk store resolving the reference of the address</param>
        /// <param name="cancellationToken">The cancellation token</param>
        /// <returns>The file, with its reference when a chunk store is given</returns>
        public static Task<FileBase> BuildSwarmFileAsync(
            this IUFileProvider fileProvider,
            SwarmAddress swarmAddress,
            IReadOnlyChunkStore? chunkStore = null,
            CancellationToken cancellationToken = default) =>
            chunkStore is null ?
                fileProvider.BuildFileAsync(new SwarmUUri(swarmAddress), cancellationToken) :
                fileProvider.BuildFileAsync(new SwarmUUri(swarmAddress), swarmAddress, chunkStore, cancellationToken);

        public static UFileProvider UseSwarmUFiles(
            this UFileProvider fileProvider,
            ISwarmClient swarmClient)
        {
            ArgumentNullException.ThrowIfNull(fileProvider);
            
            fileProvider.RegisterUUriType<SwarmUUri>(uuri => new SwarmUFile(swarmClient, uuri, fileProvider.Logger));
            return fileProvider;
        }
    }
}