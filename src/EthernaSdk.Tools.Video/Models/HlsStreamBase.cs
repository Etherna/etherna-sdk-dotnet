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
using System;
using System.Collections.Generic;
using System.Linq;

namespace Etherna.Sdk.Tools.Video.Models
{
    /// <summary>
    /// A stream of an HLS encoding with a media playlist of its own, beside its video variants: the playlist, and the
    /// files it lists.
    /// </summary>
    public abstract class HlsStreamBase
    {
        // Constructor.
        protected HlsStreamBase(
            FileBase playlistFile,
            FileBase[] mediaFiles)
        {
            ArgumentNullException.ThrowIfNull(playlistFile);
            ArgumentNullException.ThrowIfNull(mediaFiles);
            if (mediaFiles.Length == 0)
                throw new ArgumentException("Media files list can't be empty");

            MediaFiles = Array.AsReadOnly(mediaFiles);
            PlaylistFile = playlistFile;
            TotalByteSize = playlistFile.ByteSize + mediaFiles.Sum(f => f.ByteSize);
        }

        // Properties.
        /// <summary>
        /// The files the playlist lists, each once and in its order: its media initialization sections and its media
        /// segments
        /// </summary>
        public IReadOnlyCollection<FileBase> MediaFiles { get; }

        /// <summary>
        /// The media playlist of the stream
        /// </summary>
        public FileBase PlaylistFile { get; }

        /// <summary>
        /// The bytes of the playlist and of the files it lists. Another stream can list some of them too: the encoding
        /// counts each file once
        /// </summary>
        public long TotalByteSize { get; }
    }
}
