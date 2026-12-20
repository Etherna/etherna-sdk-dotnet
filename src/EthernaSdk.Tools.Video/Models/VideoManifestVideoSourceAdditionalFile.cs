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

using Etherna.SwarmSdk.Models;
using Etherna.SwarmSdk.Services;
using System;
using System.IO;

namespace Etherna.Sdk.Tools.Video.Models
{
    /// <param name="sourceRelativePath">The path of the file, relative to the source directory</param>
    /// <param name="swarmReference">The reference of the file</param>
    /// <param name="isPlaylist">Whether the file is a playlist, as the one of a variant or of an audio rendition of an
    /// Hls source: its name doesn't always tell it</param>
    public class VideoManifestVideoSourceAdditionalFile(
        string sourceRelativePath,
        SwarmReference swarmReference,
        bool isPlaylist)
    {
        // Consts.
        private const string PlaylistMimeContentType = "application/x-mpegURL";

        // Properties.
        /// <summary>
        /// The file name, used to set the download file name in mantaray
        /// </summary>
        public string FileName => Path.GetFileName(SourceRelativePath);

        /// <summary>
        /// The mime content type, used to set content type with the mantaray manifest. A playlist has its own whatever
        /// its name. Any other file has the one of the format that its extension tells, among the ones of an Hls stream
        /// (RFC 8216, 3): MPEG-TS, fragmented MP4, packed audio and WebVTT. A name that tells none of them has a generic
        /// one
        /// </summary>
        public string MimeContentType => isPlaylist ?
            PlaylistMimeContentType :
            Path.GetExtension(FileName).ToLowerInvariant() switch
            {
                ".aac" => "audio/aac",
                ".ac3" => "audio/ac3",
                ".cmfa" or ".m4a" => "audio/mp4",
                ".cmfv" or ".m4v" or ".mp4" => "video/mp4",
                ".ec3" => "audio/eac3",
                ".m3u" or ".m3u8" => PlaylistMimeContentType,
                ".m4s" => "video/iso.segment",
                ".mp3" => "audio/mpeg",
                ".ts" => "video/MP2T",
                ".vtt" or ".webvtt" => "text/vtt",
                _ => FileContentTypeProvider.DefaultContentType
            };

        public string SourceRelativePath { get; } = sourceRelativePath;

        /// <summary>
        /// Absolute swarm reference. Used to link internal mantaray path to resource.
        /// </summary>
        public SwarmReference SwarmReference { get; } = swarmReference;
        
        // Methods.
        public override bool Equals(object? obj)
        {
            if (ReferenceEquals(this, obj)) return true;
            if (obj is not VideoManifestVideoSourceAdditionalFile other) return false;
            return GetType() == other.GetType() &&
                   string.Equals(FileName, other.FileName, StringComparison.Ordinal) &&
                   string.Equals(MimeContentType, other.MimeContentType, StringComparison.Ordinal) &&
                   string.Equals(SourceRelativePath, other.SourceRelativePath, StringComparison.Ordinal) &&
                   SwarmReference.Equals(other.SwarmReference);
        }

        public override int GetHashCode() =>
            string.GetHashCode(FileName, StringComparison.Ordinal) ^
            string.GetHashCode(MimeContentType, StringComparison.Ordinal) ^
            string.GetHashCode(SourceRelativePath, StringComparison.Ordinal) ^
            SwarmReference.GetHashCode();
    }
}