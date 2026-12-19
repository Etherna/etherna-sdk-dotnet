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
using System.Text;

namespace Etherna.Sdk.Tools.Video.Models
{
    /// <summary>
    /// An HLS media playlist, of a variant stream or of a rendition, with its segments.
    /// </summary>
    public sealed class HlsMediaPlaylist
    {
        // Fields.
        private readonly (string Uri, int Position)[] listedFiles;
        private readonly string text;

        // Constructor.
        /// <param name="text">The text of the playlist</param>
        /// <param name="listedFiles">The uris of the files, each time that the text lists them and in its order, with
        /// their position in the text</param>
        /// <param name="segments">The segments</param>
        /// <param name="hasByteRanges">Whether a file is listed by its parts</param>
        /// <param name="isEncrypted">Whether a file is encrypted</param>
        /// <param name="isEnded">Whether the playlist is complete</param>
        internal HlsMediaPlaylist(
            string text,
            (string Uri, int Position)[] listedFiles,
            HlsMediaSegment[] segments,
            bool hasByteRanges,
            bool isEncrypted,
            bool isEnded)
        {
            this.listedFiles = listedFiles;
            this.text = text;
            FileUris = Array.AsReadOnly(listedFiles.Select(f => f.Uri).Distinct(StringComparer.Ordinal).ToArray());
            HasByteRanges = hasByteRanges;
            IsEncrypted = isEncrypted;
            IsEnded = isEnded;
            Segments = Array.AsReadOnly(segments);

            //each segment declares its duration rounded, so their sum can be a little less than the second it ends at
            Duration = TimeSpan.FromMilliseconds((long)Math.Round(segments.Sum(s => s.Duration.TotalMilliseconds)));
        }

        // Properties.
        /// <summary>
        /// The duration of all the segments, to the millisecond
        /// </summary>
        public TimeSpan Duration { get; }

        /// <summary>
        /// The uris of the files of the playlist, as it lists them, each once and in its order: its media initialization
        /// sections and its segments. The keys of an encrypted playlist are not among them
        /// </summary>
        public IReadOnlyList<string> FileUris { get; }

        /// <summary>
        /// True when a segment, or an initialization section, is a part of its file and not the whole of it
        /// </summary>
        public bool HasByteRanges { get; }

        /// <summary>
        /// True when a segment, or an initialization section, is encrypted
        /// </summary>
        public bool IsEncrypted { get; }

        /// <summary>
        /// True when the playlist lists all its segments. False when it can still grow, as the one of a live
        /// </summary>
        public bool IsEnded { get; }

        /// <summary>
        /// The segments, in the order of the playlist
        /// </summary>
        public IReadOnlyList<HlsMediaSegment> Segments { get; }

        // Methods.
        /// <summary>
        /// Write the playlist with another uri for each file, as for a copy of them. Everything else stays as it is, also
        /// the uris of the keys
        /// </summary>
        /// <param name="getFileUri">Gives the new uri of a file, from the one in <see cref="FileUris"/></param>
        /// <returns>The text of the new playlist</returns>
        public string ToText(Func<string, string> getFileUri)
        {
            ArgumentNullException.ThrowIfNull(getFileUri);

            var newText = new StringBuilder();
            var position = 0;
            foreach (var (uri, uriPosition) in listedFiles)
            {
                //what would be read as another uri, as a tag, or as the end of the attribute holding it
                var newUri = getFileUri(uri);
                if (newUri is null or "" or ['#', ..] ||
                    newUri != newUri.Trim() ||
                    newUri.AsSpan().IndexOfAny('"', '\r', '\n') >= 0)
                    throw new ArgumentException($"A playlist can't list a file as '{newUri}'", nameof(getFileUri));

                newText.Append(text, position, uriPosition - position).Append(newUri);
                position = uriPosition + uri.Length;
            }

            return newText.Append(text, position, text.Length - position).ToString();
        }
    }
}
