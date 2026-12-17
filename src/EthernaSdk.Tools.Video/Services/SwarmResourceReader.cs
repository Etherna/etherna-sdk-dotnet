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
using Etherna.SwarmSdk.Manifest;
using Etherna.SwarmSdk.Models;
using Etherna.SwarmSdk.Services;
using Etherna.SwarmSdk.Stores;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.Video.Services
{
    /// <summary>
    /// Reads the files of a published video manifest by their Swarm address: through the file provider when it is
    /// built with one (a Swarm file is then served whole by the bzz endpoint, one request per file), chunk by chunk
    /// through the chunk store otherwise. It resolves no entry reference: the entries are reached by their address.
    /// </summary>
    public sealed class SwarmResourceReader
    {
        // Fields.
        private readonly IChunkService? chunkService;
        private readonly IReadOnlyChunkStore? chunkStore;
        private readonly IUFileProvider? uFileProvider;

        // Constructors.
        public SwarmResourceReader(
            IChunkService chunkService,
            IReadOnlyChunkStore chunkStore)
        {
            this.chunkService = chunkService;
            this.chunkStore = chunkStore;
        }

        public SwarmResourceReader(IUFileProvider uFileProvider)
        {
            this.uFileProvider = uFileProvider;
        }

        // Methods.
        /// <summary>
        /// Get the content stream of a file, resolving its address with browser semantics (index documents,
        /// redirects to directories).
        /// </summary>
        /// <param name="address">The file address</param>
        /// <param name="cancellationToken">The cancellation token</param>
        /// <returns>The file content stream</returns>
        public async Task<Stream> GetFileStreamAsync(
            SwarmAddress address,
            CancellationToken cancellationToken = default)
        {
            if (uFileProvider is null)
                return await chunkService!.GetFileStreamFromAddressAsync(
                    address,
                    ManifestPathResolver.BrowserResolver,
                    chunkStore!,
                    cancellationToken: cancellationToken).ConfigureAwait(false);

            var uFile = uFileProvider.BuildNewUFile(new SwarmUUri(address));
            return (await uFile.ReadToStreamAsync(cancellationToken: cancellationToken).ConfigureAwait(false)).Stream;
        }
    }
}
