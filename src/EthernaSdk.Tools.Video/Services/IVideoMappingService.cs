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

using Etherna.Sdk.Tools.Video.Models;
using Etherna.SwarmSdk.Models;
using Etherna.SwarmSdk.Stores;
using System;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.Video.Services
{
    /// <summary>
    /// Maps the video of the domain to the manifest that publishes it, and back. A manifest knows nothing of the
    /// domain: building it from a video, and rebuilding a video from it, are done here, outside the manifest layer.
    /// </summary>
    public interface IVideoMappingService
    {
        /// <summary>
        /// Rebuild the video that a published manifest declares, from its entry points. The files stay on Swarm:
        /// they are read through the file provider, and each one gets its reference, so that publishing the video
        /// again writes none of them. The master playlist of an Hls encoding leads to its streams, and each stream
        /// to its segments. The thumbnails take their data from the manifest: no image is decoded.
        /// </summary>
        /// <param name="publishedManifest">The published manifest, of schema version 2</param>
        /// <param name="chunkStore">The chunk store resolving the references of the files</param>
        /// <returns>The video</returns>
        /// <exception cref="InvalidOperationException">
        /// The manifest is not valid, is not of schema version 2, has no thumbnail, or its sources are not the ones
        /// of a single Hls or Mp4 encoding.
        /// </exception>
        Task<Models.Video> BuildVideoAsync(
            PublishedVideoManifest publishedManifest,
            IReadOnlyChunkStore chunkStore);

        /// <summary>
        /// Build the manifest that publishes a video. Every file of the video must be on Swarm, with its reference.
        /// The manifest declares the entry points of the video, and carries the other files too (the segments of an
        /// Hls stream) for the mantaray manifest, which lists them all.
        /// </summary>
        /// <param name="video">The video</param>
        /// <param name="ownerEthAddress">The address of the owner of the video</param>
        /// <param name="createdAt">The creation date of the video</param>
        /// <param name="personalData">The personal data of the client publishing the video, if any</param>
        /// <param name="updatedAt">The date of the update, when the manifest replaces a published one</param>
        /// <returns>The video manifest</returns>
        /// <exception cref="InvalidOperationException">
        /// A file of the video has no Swarm reference, or its encoding can't be published.
        /// </exception>
        VideoManifest BuildVideoManifest(
            Models.Video video,
            EthAddress ownerEthAddress,
            DateTimeOffset createdAt,
            string? personalData = null,
            DateTimeOffset? updatedAt = null);
    }
}
