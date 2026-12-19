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
    public class HlsVideoEncoding(
        TimeSpan duration,
        string? encodingDirectoryPath,
        FileBase masterFile,
        HlsVideoVariant[] variants,
        HlsAudioRendition[] audioRenditions)
        : VideoEncodingBase(duration, encodingDirectoryPath, variants.Cast<VideoVariantBase>().ToArray())
    {
        // Properties.
        /// <summary>
        /// The audio renditions of the master playlist that have a playlist of their own, with the audio the variants
        /// share
        /// </summary>
        public IReadOnlyCollection<HlsAudioRendition> AudioRenditions { get; } =
            //the files of the encoding are published from this list: a variant with a rendition out of it would be mute
            variants.All(v => v.AudioRendition is null || audioRenditions.Contains(v.AudioRendition)) ?
                Array.AsReadOnly(audioRenditions) :
                throw new ArgumentException(
                    "A variant has an audio rendition that is not among the ones of the encoding",
                    nameof(audioRenditions));

        /// <summary>
        /// The master playlist, which lists the variants and the audio renditions: the entry point of the encoding
        /// </summary>
        public FileBase MasterFile { get; } = masterFile ?? throw new ArgumentNullException(nameof(masterFile));

        public override long TotalByteSize =>
            MasterFile.ByteSize + base.TotalByteSize + AudioRenditions.Sum(r => r.TotalByteSize);
    }
}