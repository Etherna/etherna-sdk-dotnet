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
    /// A variant of an HLS encoding with the audio alone: a variant stream of the master playlist without a video, as
    /// the one a player falls back on with a slow connection.
    /// </summary>
    public sealed class HlsAudioVariant(
        FileBase playlistFile,
        FileBase[] mediaFiles,
        string? codecs)
        : HlsStreamBase(playlistFile, mediaFiles)
    {
        // Properties.
        /// <summary>
        /// The codecs of the variant, as the master playlist declares them in its CODECS attribute, null when it
        /// declares none
        /// </summary>
        public string? Codecs { get; } = codecs;
    }
}
