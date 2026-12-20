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
    /// A rendition of an HLS master playlist: an alternative media of the variant streams that name its group, as the
    /// audio they share.
    /// </summary>
    public sealed class HlsRenditionInfo
    {
        // Constructor.
        internal HlsRenditionInfo(
            HlsRenditionType type,
            string groupId,
            string? name,
            string? language,
            bool isDefault,
            string? uri)
        {
            GroupId = groupId;
            IsDefault = isDefault;
            Language = language;
            Name = name;
            Type = type;
            Uri = uri;
        }

        // Properties.
        /// <summary>
        /// The group of the rendition, the one its variant streams name
        /// </summary>
        public string GroupId { get; }

        /// <summary>
        /// True when the playlist declares it the one of its group to play, unless the viewer chooses another
        /// </summary>
        public bool IsDefault { get; }

        /// <summary>
        /// The language of its media, as the playlist declares it (RFC 5646), null when it declares none
        /// </summary>
        public string? Language { get; }

        /// <summary>
        /// Its name for a viewer, null when the playlist declares none
        /// </summary>
        public string? Name { get; }

        /// <summary>
        /// The type of its media
        /// </summary>
        public HlsRenditionType Type { get; }

        /// <summary>
        /// The uri of its media playlist, as the master playlist lists it: relative to its directory, or absolute.
        /// Null when its media is in the variant streams.
        /// </summary>
        [SuppressMessage("Design", "CA1056:URI-like properties should not be strings")]
        public string? Uri { get; }
    }
}
