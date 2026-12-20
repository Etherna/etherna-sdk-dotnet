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

using System;
using System.Collections.Generic;

namespace Etherna.Sdk.Tools.Video.Models
{
    /// <summary>
    /// An HLS master playlist, with its variant streams, its i-frame streams and its renditions.
    /// </summary>
    public sealed class HlsMasterPlaylist
    {
        // Constructor.
        internal HlsMasterPlaylist(
            HlsStreamInfo[] streams,
            HlsStreamInfo[] iFrameStreams,
            HlsRenditionInfo[] renditions)
        {
            IFrameStreams = Array.AsReadOnly(iFrameStreams);
            Renditions = Array.AsReadOnly(renditions);
            Streams = Array.AsReadOnly(streams);
        }

        // Properties.
        /// <summary>
        /// The i-frame streams, in the order of the playlist: each has the key frames of a variant stream, and names
        /// no audio group
        /// </summary>
        public IReadOnlyList<HlsStreamInfo> IFrameStreams { get; }

        /// <summary>
        /// The renditions, in the order of the playlist
        /// </summary>
        public IReadOnlyList<HlsRenditionInfo> Renditions { get; }

        /// <summary>
        /// The variant streams, in the order of the playlist
        /// </summary>
        public IReadOnlyList<HlsStreamInfo> Streams { get; }
    }
}
