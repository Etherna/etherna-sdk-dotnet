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
    /// An audio stream of an Hls source, as its master playlist lists it: the playlist of an audio rendition, or of a
    /// variant stream with the audio alone, its codecs and the bytes of its files, the weight of a whole listening
    /// </summary>
    public class VideoManifestVideoSourceAudio(
        string sourceRelativePath,
        string? codecs,
        long totalSourceSize)
    {
        // Properties.
        /// <summary>
        /// The codecs of the stream, as the master playlist declares them for a variant stream, null when it declares
        /// none: it never does for a rendition. They tell apart the encodings of a content, as its lossy and its
        /// lossless one
        /// </summary>
        public string? Codecs { get; } = codecs;

        /// <summary>
        /// The path of the playlist of the stream, relative to the source directory
        /// </summary>
        public string SourceRelativePath { get; } = sourceRelativePath;

        /// <summary>
        /// The bytes of the files of the stream: its playlist, its initialization sections and its segments
        /// </summary>
        public long TotalSourceSize { get; } = totalSourceSize;

        // Methods.
        public override bool Equals(object? obj)
        {
            if (ReferenceEquals(this, obj)) return true;
            if (obj is not VideoManifestVideoSourceAudio other) return false;
            return GetType() == other.GetType() &&
                   string.Equals(Codecs, other.Codecs, StringComparison.Ordinal) &&
                   string.Equals(SourceRelativePath, other.SourceRelativePath, StringComparison.Ordinal) &&
                   TotalSourceSize.Equals(other.TotalSourceSize);
        }

        public override int GetHashCode()
        {
            var hashCode = new HashCode();
            hashCode.Add(Codecs, StringComparer.Ordinal);
            hashCode.Add(SourceRelativePath, StringComparer.Ordinal);
            hashCode.Add(TotalSourceSize);
            return hashCode.ToHashCode();
        }
    }
}
