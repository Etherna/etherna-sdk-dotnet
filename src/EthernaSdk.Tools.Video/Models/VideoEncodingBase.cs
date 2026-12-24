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
using System.Linq;

namespace Etherna.Sdk.Tools.Video.Models
{
    /// <summary>
    /// The encoding of a content: its video variants, and what else its format has. It has something to play: at least
    /// a video variant, or the audio alone.
    /// </summary>
    public abstract class VideoEncodingBase
    {
        // Constructor.
        /// <param name="duration">The duration of the content</param>
        /// <param name="encodingDirectoryPath">The directory of the files of the encoding</param>
        /// <param name="variants">The video variants</param>
        /// <param name="hasAudioVariants">Whether the encoding has variants with the audio alone, which play without a
        /// video variant: an encoding that has none needs a video variant</param>
        protected VideoEncodingBase(
            TimeSpan duration,
            string? encodingDirectoryPath,
            VideoVariantBase[] variants,
            bool hasAudioVariants)
        {
            ArgumentNullException.ThrowIfNull(variants);
            if (variants.Length == 0 && !hasAudioVariants)
                throw new ArgumentException("An encoding has at least a variant");

            Duration = duration;
            EncodingDirectoryPath = encodingDirectoryPath;
            Variants = variants;
        }

        // Properties.
        /// <summary>
        /// The video variant of the highest resolution, null when the encoding has the audio alone
        /// </summary>
        public VideoVariantBase? BestVariant => Variants.MaxBy(v => v.Height);
        public TimeSpan Duration { get; }
        public string? EncodingDirectoryPath { get; }

        /// <summary>
        /// Whether the encoding has the audio alone, as the one of a song or of a recorded talk: it has no video
        /// variant
        /// </summary>
        public bool IsAudioOnly => Variants.Count == 0;
        public virtual long TotalByteSize => Variants.Sum(v => v.TotalByteSize);

        /// <summary>
        /// The video variants. An encoding with the audio alone has none
        /// </summary>
        public IReadOnlyCollection<VideoVariantBase> Variants { get; }
    }
}