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

using System.Diagnostics.CodeAnalysis;

namespace Etherna.Sdk.Tools.Video.Models
{
    /// <summary>
    /// A variant stream of an HLS master playlist: its playlist, and the resolution it declares.
    /// </summary>
    public sealed class HlsStreamInfo
    {
        // Constructor.
        internal HlsStreamInfo(
            string uri,
            int? width,
            int? height)
        {
            Height = height;
            Uri = uri;
            Width = width;
        }

        // Properties.
        /// <summary>
        /// The height of the resolution, null when the stream declares none
        /// </summary>
        public int? Height { get; }

        /// <summary>
        /// The uri of the stream playlist, as the master playlist lists it: relative to its directory, or absolute
        /// </summary>
        [SuppressMessage("Design", "CA1056:URI-like properties should not be strings")]
        public string Uri { get; }

        /// <summary>
        /// The width of the resolution, null when the stream declares none
        /// </summary>
        public int? Width { get; }
    }
}
