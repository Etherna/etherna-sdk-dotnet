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
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Etherna.Sdk.Tools.Video.Models
{
    public class VideoManifestVideoSource(
        string sourceRelativePath,
        VideoType videoType,
        string? quality,
        long totalSourceSize,
        VideoManifestVideoSourceVariant[] variants,
        VideoManifestVideoSourceAudio[] audioStreams,
        VideoManifestVideoSourceAdditionalFile[] additionalFiles,
        SwarmReference? directContentReference)
    {
        // Properties.
        /// <summary>
        /// The files of the source that are not its entry point, as the segments of an Hls stream: the mantaray
        /// manifest lists them, the details of the manifest don't. A manifest read from Swarm has none
        /// </summary>
        public IEnumerable<(SwarmUri Uri, VideoManifestVideoSourceAdditionalFile File)> AdditionalFiles =>
            additionalFiles.Select(f => (BuildUri(f.SourceRelativePath), f));

        /// <summary>
        /// The audio streams that the master playlist of an Hls source of a 3.0 manifest lists, with the bytes of
        /// their files: its audio renditions, and its variant streams with the audio alone. Empty for any other source
        /// </summary>
        public IEnumerable<(SwarmUri Uri, VideoManifestVideoSourceAudio AudioStream)> AudioStreams =>
            audioStreams.Select(r => (BuildUri(r.SourceRelativePath), r));

        /// <summary>
        /// Content direct swarm reference. Used to link internal mantaray path to resource. A manifest read from Swarm
        /// doesn't resolve it: the content is at the uri of the source in the manifest (a v1 manifest gives the
        /// reference itself).
        /// </summary>
        public SwarmReference? ContentSwarmReference { get; } = directContentReference;
        
        /// <summary>
        /// The file name, used to set the download file name in mantaray
        /// </summary>
        public string FileName => Path.GetFileName(SourceRelativePath);

        /// <summary>
        /// The video mime content type, used to set content type with the mantaray manifest
        /// </summary>
        public string MimeContentType => VideoType switch
        {
            VideoType.Dash => "application/dash+xml",
            VideoType.Hls => "application/x-mpegURL",
            VideoType.Mp4 => "video/mp4",
            _ => throw new NotSupportedException()
        };

        /// <summary>
        /// The video stream quality
        /// </summary>
        public string? Quality { get; } = quality;

        /// <summary>
        /// Relative path inside the source directory
        /// </summary>
        public string SourceRelativePath { get; } = sourceRelativePath;

        /// <summary>
        /// The bytes of the source, with every file it leads to: the file of an Mp4 source, the master playlist with
        /// every playlist it lists and their files, each counted once, for the Hls source of a 3.0 manifest, a stream
        /// for a 2.x one
        /// </summary>
        public long TotalSourceSize { get; } = totalSourceSize;

        /// <summary>
        /// The variants that the master playlist of an Hls source of a 3.0 manifest lists, each with its quality, its
        /// codecs and the bytes of its files. Empty for any other source
        /// </summary>
        public IEnumerable<(SwarmUri Uri, VideoManifestVideoSourceVariant Variant)> Variants =>
            variants.Select(v => (BuildUri(v.SourceRelativePath), v));

        /// <summary>
        /// The video type, used to derive mime conten type
        /// </summary>
        public VideoType VideoType { get; } = videoType;

        // Methods.
        public override bool Equals(object? obj)
        {
            if (ReferenceEquals(this, obj)) return true;
            if (obj is not VideoManifestVideoSource other) return false;
            return GetType() == other.GetType() &&
                   ContentSwarmReference.Equals(other.ContentSwarmReference) &&
                   string.Equals(FileName, other.FileName, StringComparison.Ordinal) &&
                   string.Equals(MimeContentType, other.MimeContentType, StringComparison.Ordinal) &&
                   string.Equals(Quality, other.Quality, StringComparison.Ordinal) &&
                   string.Equals(SourceRelativePath, other.SourceRelativePath, StringComparison.Ordinal) &&
                   TotalSourceSize.Equals(other.TotalSourceSize) &&
                   VideoType.Equals(other.VideoType) &&
                   AdditionalFiles.SequenceEqual(other.AdditionalFiles) &&
                   AudioStreams.SequenceEqual(other.AudioStreams) &&
                   Variants.SequenceEqual(other.Variants);
        }

        public override int GetHashCode()
        {
            var hashCode = new HashCode();
            hashCode.Add(ContentSwarmReference);
            hashCode.Add(FileName, StringComparer.Ordinal);
            hashCode.Add(MimeContentType, StringComparer.Ordinal);
            hashCode.Add(Quality, StringComparer.Ordinal);
            hashCode.Add(SourceRelativePath, StringComparer.Ordinal);
            hashCode.Add(TotalSourceSize);
            hashCode.Add(VideoType);
            foreach (var additionalFile in AdditionalFiles)
                hashCode.Add(additionalFile);
            foreach (var audioStream in AudioStreams)
                hashCode.Add(audioStream);
            foreach (var variant in Variants)
                hashCode.Add(variant);
            return hashCode.ToHashCode();
        }

        // Static methods.
        public static string GetManifestVideoSourceBaseDirectory(VideoType videoType) =>
            $"sources/{videoType.ToString().ToLowerInvariant()}/";

        // Helpers.
        /// <summary>
        /// Build the uri in the manifest of a file of the source, from its path relative to the source directory
        /// </summary>
        private SwarmUri BuildUri(string sourceRelativePath) =>
            new(GetManifestVideoSourceBaseDirectory(VideoType) + sourceRelativePath, UriKind.Relative);
    }
}