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
    /// An audio rendition of an Hls source, as its master playlist lists it: its playlist and the bytes of its files,
    /// the weight of a whole listening
    /// </summary>
    public class VideoManifestVideoSourceAudioRendition(
        string sourceRelativePath,
        long totalSourceSize)
    {
        // Properties.
        /// <summary>
        /// The path of the playlist of the rendition, relative to the source directory
        /// </summary>
        public string SourceRelativePath { get; } = sourceRelativePath;

        /// <summary>
        /// The bytes of the files of the rendition: its playlist, its initialization sections and its segments
        /// </summary>
        public long TotalSourceSize { get; } = totalSourceSize;

        // Methods.
        public override bool Equals(object? obj)
        {
            if (ReferenceEquals(this, obj)) return true;
            if (obj is not VideoManifestVideoSourceAudioRendition other) return false;
            return GetType() == other.GetType() &&
                   string.Equals(SourceRelativePath, other.SourceRelativePath, StringComparison.Ordinal) &&
                   TotalSourceSize.Equals(other.TotalSourceSize);
        }

        public override int GetHashCode() =>
            HashCode.Combine(string.GetHashCode(SourceRelativePath, StringComparison.Ordinal), TotalSourceSize);
    }
}
