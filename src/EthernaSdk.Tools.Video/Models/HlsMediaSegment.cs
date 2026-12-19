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
using System.Diagnostics.CodeAnalysis;

namespace Etherna.Sdk.Tools.Video.Models
{
    /// <summary>
    /// A segment of an HLS media playlist: its file, its duration, and the initialization section it is played with.
    /// </summary>
    public sealed class HlsMediaSegment
    {
        // Constructor.
        internal HlsMediaSegment(
            string uri,
            TimeSpan duration,
            string? initializationSectionUri)
        {
            Duration = duration;
            InitializationSectionUri = initializationSectionUri;
            Uri = uri;
        }

        // Properties.
        public TimeSpan Duration { get; }

        /// <summary>
        /// The uri of the file with the media initialization section of the segment, as the playlist lists it, null when
        /// the segment needs none, as an MPEG-TS one
        /// </summary>
        [SuppressMessage("Design", "CA1056:URI-like properties should not be strings")]
        public string? InitializationSectionUri { get; }

        /// <summary>
        /// The uri of the file of the segment, as the playlist lists it: relative to its directory, or absolute
        /// </summary>
        [SuppressMessage("Design", "CA1056:URI-like properties should not be strings")]
        public string Uri { get; }
    }
}
