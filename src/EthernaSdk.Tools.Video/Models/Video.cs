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
    /// A video as an application publishes it: its texts, its encoding, its thumbnails and its subtitles. A content
    /// with the audio alone, as a song or a recorded talk, is one too: its encoding has no video variant.
    /// </summary>
#pragma warning disable CA1724 //the name of the aggregate is the one of the last segment of the namespace of the tools
    public class Video
#pragma warning restore CA1724
    {
        // Constructor.
        public Video(
            string title,
            string description,
            bool isNsfw,
            SubtitleFile[] subtitleFiles,
            ThumbnailFile[] thumbnailFiles,
            VideoEncodingBase videoEncoding)
        {
            ArgumentNullException.ThrowIfNull(description);
            ArgumentNullException.ThrowIfNull(subtitleFiles);
            ArgumentNullException.ThrowIfNull(thumbnailFiles);
            ArgumentNullException.ThrowIfNull(title);
            ArgumentNullException.ThrowIfNull(videoEncoding);

            if (thumbnailFiles.Length == 0)
                throw new ArgumentException("Must exist at least a thumbnail");

            Description = description;
            IsNsfw = isNsfw;
            SubtitleFiles = subtitleFiles;
            ThumbnailFiles = thumbnailFiles;
            Title = title;
            VideoEncoding = videoEncoding;
        }

        // Properties.
        /// <summary>
        /// The aspect ratio of the video, taken from its widest variant. Null for a content with the audio alone,
        /// which has no video
        /// </summary>
        public float? AspectRatio =>
            VideoEncoding.Variants.MaxBy(v => v.Width) is { } widestVariant ?
                (float)widestVariant.Width / widestVariant.Height :
                null;
        public string Description { get; }
        /// <summary>
        /// The duration of the video, which is the one of its encoding
        /// </summary>
        public TimeSpan Duration => VideoEncoding.Duration;
        /// <summary>
        /// Whether the content has the audio alone: its encoding has no video variant
        /// </summary>
        public bool IsAudioOnly => VideoEncoding.IsAudioOnly;
        /// <summary>
        /// Whether the author marked the video as not safe for work
        /// </summary>
        public bool IsNsfw { get; }
        public IReadOnlyCollection<SubtitleFile> SubtitleFiles { get; }
        /// <summary>
        /// The aspect ratio of the thumbnail images, which is not always the one of the video. It is taken
        /// from the widest image, the one whose sizes are rounded the least
        /// </summary>
        public float ThumbnailAspectRatio => ThumbnailFiles.MaxBy(t => t.Width)!.AspectRatio;
        public string ThumbnailBlurhash => ThumbnailFiles.First().Blurhash;
        public IReadOnlyCollection<ThumbnailFile> ThumbnailFiles { get; }
        public string Title { get; }
        public VideoEncodingBase VideoEncoding { get; }
    }
}
