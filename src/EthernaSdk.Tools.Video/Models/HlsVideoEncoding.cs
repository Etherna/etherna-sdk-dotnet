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
    /// An HLS encoding: its master playlist, and the streams that it lists. With no video variant it is the one of a
    /// content with the audio alone, which plays its variants with the audio alone
    /// </summary>
    public class HlsVideoEncoding : VideoEncodingBase
    {
        // Constructor.
        public HlsVideoEncoding(
            TimeSpan duration,
            string? encodingDirectoryPath,
            FileBase masterFile,
            HlsVideoVariant[] variants,
            HlsAudioVariant[] audioVariants,
            HlsRendition[] renditions,
            HlsIFramePlaylist[] iFramePlaylists)
            : base(
                duration,
                encodingDirectoryPath,
                variants.Cast<VideoVariantBase>().ToArray(),
                audioVariants is { Length: > 0 })
        {
            ArgumentNullException.ThrowIfNull(audioVariants);
            ArgumentNullException.ThrowIfNull(iFramePlaylists);
            ArgumentNullException.ThrowIfNull(masterFile);
            ArgumentNullException.ThrowIfNull(renditions);

            //the files of the encoding are published from these lists: a variant with a rendition out of them would
            //be mute
            if (variants.Any(v => v.AudioRendition is not null && !renditions.Contains(v.AudioRendition)))
                throw new ArgumentException(
                    "A variant has an audio rendition that is not among the ones of the encoding",
                    nameof(renditions));

            AudioVariants = Array.AsReadOnly(audioVariants);
            IFramePlaylists = Array.AsReadOnly(iFramePlaylists);
            MasterFile = masterFile;
            Renditions = Array.AsReadOnly(renditions);

            /* More streams can list the same playlist, as the same video with the audio of each codec, and more
             * playlists the same file, as an i-frame playlist the segments of its variant: each is of the encoding
             * once. */
            var streams = variants.Select(v => (PlaylistFile: v.EntryFile, v.MediaFiles))
                .Concat(audioVariants.Concat<HlsStreamBase>(renditions).Concat(iFramePlaylists)
                    .Select(s => (s.PlaylistFile, s.MediaFiles)))
                .ToArray();
            MediaFiles = Array.AsReadOnly(streams.SelectMany(s => s.MediaFiles).DistinctBy(f => f.UUri).ToArray());
            PlaylistFiles = Array.AsReadOnly(streams.Select(s => s.PlaylistFile).DistinctBy(f => f.UUri).ToArray());
        }

        // Properties.
        /// <summary>
        /// The variants with the audio alone: the variant streams of the master playlist without a video. They are
        /// all that an encoding with no video variant plays, as the encodings of a content at more bitrates or with
        /// more codecs
        /// </summary>
        public IReadOnlyCollection<HlsAudioVariant> AudioVariants { get; }

        /// <summary>
        /// The playlists of the i-frame streams of the master playlist
        /// </summary>
        public IReadOnlyCollection<HlsIFramePlaylist> IFramePlaylists { get; }

        /// <summary>
        /// The master playlist, which lists the playlists of the encoding: its entry point
        /// </summary>
        public FileBase MasterFile { get; }

        /// <summary>
        /// The files that the playlists of the encoding list, each once: their media initialization sections and their
        /// media segments
        /// </summary>
        public IReadOnlyCollection<FileBase> MediaFiles { get; }

        /// <summary>
        /// The media playlists that the master playlist lists, each once: the ones of the variants, of the variants
        /// with the audio alone, of the renditions and of the i-frame streams
        /// </summary>
        public IReadOnlyCollection<FileBase> PlaylistFiles { get; }

        /// <summary>
        /// The renditions of the master playlist that have a playlist of their own, of any type: the audio the variants
        /// share, the audio of another language, the subtitles
        /// </summary>
        public IReadOnlyCollection<HlsRendition> Renditions { get; }

        /// <summary>
        /// The bytes of the master playlist and of every file of the encoding, each counted once
        /// </summary>
        public override long TotalByteSize =>
            MasterFile.ByteSize + PlaylistFiles.Sum(f => f.ByteSize) + MediaFiles.Sum(f => f.ByteSize);
    }
}
