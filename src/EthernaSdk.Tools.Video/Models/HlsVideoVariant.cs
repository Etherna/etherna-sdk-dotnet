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
    public class HlsVideoVariant : VideoVariantBase
    {
        // Constructor.
        public HlsVideoVariant(
            FileBase hlsStreamPlaylistFile,
            FileBase[] mediaFiles,
            int height,
            int width,
            string? codecs,
            HlsRendition? audioRendition)
            : base(height, width)
        {
            ArgumentNullException.ThrowIfNull(hlsStreamPlaylistFile);
            ArgumentNullException.ThrowIfNull(mediaFiles);
            if (mediaFiles.Length == 0)
                throw new ArgumentException("Media files list can't be empty");
            if (audioRendition is not null && audioRendition.Type != HlsRenditionType.Audio)
                throw new ArgumentException(
                    $"A rendition of type {audioRendition.Type} is not the audio of a variant",
                    nameof(audioRendition));

            AudioRendition = audioRendition;
            Codecs = codecs;
            EntryFile = hlsStreamPlaylistFile;
            MediaFiles = Array.AsReadOnly(mediaFiles);
            TotalByteSize = hlsStreamPlaylistFile.ByteSize + mediaFiles.Sum(s => s.ByteSize);
        }

        // Properties.
        /// <summary>
        /// The audio rendition that the variant plays with, unless the viewer chooses another of its group. Null when the
        /// audio of the variant is inside its own stream, or when the variant has no audio
        /// </summary>
        public HlsRendition? AudioRendition { get; }

        /// <summary>
        /// The codecs of the variant, as the master playlist declares them in its CODECS attribute, null when it
        /// declares none
        /// </summary>
        public string? Codecs { get; }
        public override FileBase EntryFile { get; }

        /// <summary>
        /// The files the stream playlist lists, each once and in its order: its media initialization sections, as the
        /// one of a fragmented MP4 stream, and its media segments
        /// </summary>
        public IReadOnlyCollection<FileBase> MediaFiles { get; }
        public override long TotalByteSize { get; }
    }
}