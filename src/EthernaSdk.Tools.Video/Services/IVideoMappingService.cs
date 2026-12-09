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
using System;

namespace Etherna.Sdk.Tools.Video.Services
{
    /// <summary>
    /// Maps the video of the domain to the manifest that publishes it. A manifest knows nothing of the domain:
    /// building it from a video is done here, outside the manifest layer.
    /// </summary>
    public interface IVideoMappingService
    {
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
