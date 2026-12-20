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

namespace Etherna.Sdk.Tools.Video.Models
{
    /// <summary>
    /// A rendition of an HLS encoding with a media playlist of its own: an alternative media of its variants, as the
    /// audio they share, the audio of another language, or the subtitles.
    /// </summary>
    public sealed class HlsRendition(
        FileBase playlistFile,
        FileBase[] mediaFiles,
        HlsRenditionType type,
        string? name,
        string? language)
        : HlsStreamBase(playlistFile, mediaFiles)
    {
        // Properties.
        /// <summary>
        /// The language of the rendition, as the master playlist declares it (RFC 5646), null when it declares none
        /// </summary>
        public string? Language { get; } = language;

        /// <summary>
        /// The name of the rendition for a viewer, as the master playlist declares it, null when it declares none
        /// </summary>
        public string? Name { get; } = name;

        /// <summary>
        /// The type of its media
        /// </summary>
        public HlsRenditionType Type { get; } = type;
    }
}
