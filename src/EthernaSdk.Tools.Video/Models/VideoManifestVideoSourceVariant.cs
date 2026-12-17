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

namespace Etherna.Sdk.Tools.Video.Models
{
    /// <summary>
    /// A variant of an Hls source, as its master playlist lists it: the playlist of its stream, its quality, its codecs
    /// and the bytes of its files, the weight of a whole view at its quality but for the audio rendition it plays with
    /// </summary>
    public class VideoManifestVideoSourceVariant(
        string sourceRelativePath,
        string quality,
        string? codecs,
        long totalSourceSize)
    {
        // Properties.
        /// <summary>
        /// The codecs of the variant, as the master playlist declares them, null when it declares none
        /// </summary>
        public string? Codecs { get; } = codecs;

        /// <summary>
        /// The quality of the variant
        /// </summary>
        public string Quality { get; } = quality;

        /// <summary>
        /// The path of the playlist of the stream, relative to the source directory
        /// </summary>
        public string SourceRelativePath { get; } = sourceRelativePath;

        /// <summary>
        /// The bytes of the files of the variant: its playlist, its initialization sections and its segments
        /// </summary>
        public long TotalSourceSize { get; } = totalSourceSize;

        // Methods.
        public override bool Equals(object? obj)
        {
            if (ReferenceEquals(this, obj)) return true;
            if (obj is not VideoManifestVideoSourceVariant other) return false;
            return GetType() == other.GetType() &&
                   string.Equals(Codecs, other.Codecs, StringComparison.Ordinal) &&
                   string.Equals(Quality, other.Quality, StringComparison.Ordinal) &&
                   string.Equals(SourceRelativePath, other.SourceRelativePath, StringComparison.Ordinal) &&
                   TotalSourceSize.Equals(other.TotalSourceSize);
        }

        public override int GetHashCode()
        {
            var hashCode = new HashCode();
            hashCode.Add(Codecs, StringComparer.Ordinal);
            hashCode.Add(Quality, StringComparer.Ordinal);
            hashCode.Add(SourceRelativePath, StringComparer.Ordinal);
            hashCode.Add(TotalSourceSize);
            return hashCode.ToHashCode();
        }
    }
}
