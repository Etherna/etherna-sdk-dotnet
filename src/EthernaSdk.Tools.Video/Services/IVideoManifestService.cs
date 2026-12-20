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
using Etherna.Sdk.Tools.Video.Models;
using Etherna.SwarmSdk.Hashing.Postage;
using Etherna.SwarmSdk.Models;
using Etherna.SwarmSdk.Stores;
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.Video.Services
{
    public interface IVideoManifestService
    {
        /// <summary>
        /// Write the chunks of a video manifest into a local directory, ready to be uploaded: its preview and details
        /// files, and the mantaray manifest listing them with the files of the video, which must have their swarm
        /// reference.
        /// </summary>
        /// <param name="manifest">The video manifest</param>
        /// <param name="chunksDirectory">The directory of the chunks</param>
        /// <param name="createDirectory">True to create the directory when it doesn't exist</param>
        /// <param name="postageStamper">The stamper of the chunks, whose issuer counts them in the buckets of the
        /// postage batch, a new one when null. Calls sharing one count once a chunk they repeat</param>
        /// <param name="compactLevel">The compaction level [0, 65535], 0 for none: the keys tried per chunk to place
        /// it in the bucket of the issuer with fewer collisions</param>
        /// <param name="cancellationToken">The cancellation token</param>
        /// <returns>The reference of the manifest</returns>
        /// <exception cref="System.InvalidOperationException">A file of the manifest has no swarm reference</exception>
        /// <exception cref="VideoManifestValidationException">
        /// The manifest was read from an earlier schema version, and breaks the rules of the one it is written with.
        /// Nothing is written.
        /// </exception>
        Task<SwarmReference> CreateVideoManifestChunksAsync(
            VideoManifest manifest,
            string chunksDirectory,
            bool createDirectory = true,
            IPostageStamper? postageStamper = null,
            ushort compactLevel = 0,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get a published video manifest, reading its files chunk by chunk through the chunk store. It gives what
        /// the manifest declares: the entries are reached at their uri in the manifest, without resolving their
        /// references, and the files they lead to (as the segments of an Hls stream) are not looked for.
        /// </summary>
        /// <param name="manifestReference">The manifest root reference</param>
        /// <param name="chunkStore">The chunk store</param>
        /// <param name="cancellationToken">The cancellation token</param>
        /// <returns>The published video manifest, with its validation errors. A malformed document is one of them: an
        /// exception means that a read failed, or was canceled</returns>
        Task<PublishedVideoManifest> GetPublishedVideoManifestAsync(
            SwarmReference manifestReference,
            IReadOnlyChunkStore chunkStore,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get a published video manifest, reading its files through the file provider: a Swarm file provider serves
        /// each file whole from the bzz endpoint, instead of composing it chunk by chunk. It gives what the manifest
        /// declares: the entries are reached at their uri in the manifest, without resolving their references, and
        /// the files they lead to (as the segments of an Hls stream) are not looked for.
        /// </summary>
        /// <param name="manifestReference">The manifest root reference</param>
        /// <param name="uFileProvider">The file provider, reading the files</param>
        /// <param name="cancellationToken">The cancellation token</param>
        /// <returns>The published video manifest, with its validation errors. A malformed document is one of them: an
        /// exception means that a read failed, or was canceled</returns>
        Task<PublishedVideoManifest> GetPublishedVideoManifestAsync(
            SwarmReference manifestReference,
            IUFileProvider uFileProvider,
            CancellationToken cancellationToken = default);
    }
}