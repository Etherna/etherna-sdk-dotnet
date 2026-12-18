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

using Etherna.Sdk.Tools.Video.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;

namespace Etherna.Sdk.Tools.Video.Serialization
{
    /// <summary>
    /// Reads HLS playlists (RFC 8216) as the video tools need them: the variant streams and the renditions of a master
    /// playlist, and the files of a media playlist. The other tags are ignored.
    /// </summary>
    internal static class HlsPlaylistParser
    {
        // Consts.
        private const char ByteOrderMark = '\uFEFF';
        private const char ByteRangeOffsetSeparator = '@';
        private const string HeaderTag = "#EXTM3U";
        private const string MapByteRangeAttribute = "BYTERANGE";
        private const string MapTag = "#EXT-X-MAP";
        private const string MapUriAttribute = "URI";
        private const string RenditionGroupIdAttribute = "GROUP-ID";
        private const string RenditionTag = "#EXT-X-MEDIA";
        private const string RenditionTypeAttribute = "TYPE";
        private const string RenditionUriAttribute = "URI";
        private const string SegmentByteRangeTag = "#EXT-X-BYTERANGE";
        private const string SegmentDurationTag = "#EXTINF";
        private const string StreamAudioAttribute = "AUDIO";
        private const string StreamCodecsAttribute = "CODECS";
        private const string StreamResolutionAttribute = "RESOLUTION";
        private const string StreamTag = "#EXT-X-STREAM-INF";
        private const string TagPrefix = "#EXT";

        // Static methods.
        /// <summary>
        /// Read the files of a media playlist: its media initialization sections and its segments, in the order of
        /// the playlist, each file once
        /// </summary>
        /// <param name="playlistText">The text of the playlist</param>
        /// <returns>The uris of the files, as the playlist lists them, and whether it lists a segment among them</returns>
        /// <exception cref="FormatException">The text is not a valid playlist</exception>
        public static (IReadOnlyList<string> FileUris, bool HasSegments) ParseMediaPlaylist(string playlistText)
        {
            /* A file is listed once also when the playlist reads it more times: as byte ranges, or as both the
             * initialization section and the segments. A byte range is a part of its file, which is listed whole.
             * The keys are not files of the stream. */
            List<string> fileUris = [];
            var hasSegments = false;
            HashSet<string> listedFileUris = new(StringComparer.Ordinal);
            int? segmentDurationLineNumber = null;
            foreach (var (number, text) in ReadLines(playlistText))
            {
                // A segment is its duration tag, and the uri that follows it (RFC 8216, 4.3.2.1).
                if (text is not ['#', ..])
                {
                    if (segmentDurationLineNumber is null)
                        throw new FormatException(
                            $"The playlist has a segment uri without {SegmentDurationTag} before it, at line {number}");
                    segmentDurationLineNumber = null;
                    hasSegments = true;
                    if (listedFileUris.Add(text))
                        fileUris.Add(text);
                    continue;
                }

                var (name, value) = SplitTag(text);
                if (name == SegmentDurationTag)
                    segmentDurationLineNumber = number;
                else if (name == SegmentByteRangeTag)
                {
                    if (!IsByteRange(value))
                        throw new FormatException($"The playlist has an invalid byte range, at line {number}");
                }
                else if (name == MapTag)
                {
                    /* A media initialization section is the URI attribute of its tag, and the BYTERANGE one, when
                     * present, is the part of that file holding it (RFC 8216, 4.3.2.5). */
                    var attributes = ParseAttributeList(value, number);
                    var mapUri = attributes.GetValueOrDefault(MapUriAttribute) ??
                        throw new FormatException(
                            $"The playlist has a {MapTag} tag without {MapUriAttribute}, at line {number}");
                    if (attributes.TryGetValue(MapByteRangeAttribute, out var mapByteRange) && !IsByteRange(mapByteRange))
                        throw new FormatException($"The playlist has an invalid byte range, at line {number}");
                    if (listedFileUris.Add(mapUri))
                        fileUris.Add(mapUri);
                }
            }

            if (segmentDurationLineNumber is not null)
                throw new FormatException(
                    $"The playlist has a {SegmentDurationTag} tag without segment uri after it, at line {segmentDurationLineNumber}");

            return (fileUris, hasSegments);
        }

        /// <summary>
        /// Read a master playlist: a playlist that lists its variant streams
        /// </summary>
        /// <param name="playlistText">The text of the playlist</param>
        /// <param name="masterPlaylist">The master playlist, null when the playlist lists no variant stream</param>
        /// <returns>True when the playlist is a master playlist</returns>
        /// <exception cref="FormatException">The text is not a valid playlist</exception>
        public static bool TryParseMasterPlaylist(
            string playlistText,
            [NotNullWhen(true)] out HlsMasterPlaylist? masterPlaylist)
        {
            // The i-frame streams (EXT-X-I-FRAME-STREAM-INF) are not variant streams, and are not read.
            var lines = ReadLines(playlistText);
            List<HlsRenditionInfo> renditions = [];
            List<(int LineNumber, string GroupId)> streamAudioGroups = [];
            List<HlsStreamInfo> streams = [];
            for (var i = 0; i < lines.Length; i++)
            {
                var (number, text) = lines[i];
                var (name, value) = SplitTag(text);
                if (name == RenditionTag)
                {
                    /* A rendition is its type, its group and the uri of its media playlist, which a rendition whose
                     * media is in the variant streams doesn't have (RFC 8216, 4.3.4.1). */
                    var renditionAttributes = ParseAttributeList(value, number);
                    var type = renditionAttributes.GetValueOrDefault(RenditionTypeAttribute) switch
                    {
                        "AUDIO" => HlsRenditionType.Audio,
                        "CLOSED-CAPTIONS" => HlsRenditionType.ClosedCaptions,
                        "SUBTITLES" => HlsRenditionType.Subtitles,
                        "VIDEO" => HlsRenditionType.Video,
                        _ => throw new FormatException(
                            $"The playlist has a {RenditionTag} tag without a valid {RenditionTypeAttribute}, at line {number}")
                    };
                    var groupId = renditionAttributes.GetValueOrDefault(RenditionGroupIdAttribute) ??
                        throw new FormatException(
                            $"The playlist has a {RenditionTag} tag without {RenditionGroupIdAttribute}, at line {number}");
                    renditions.Add(new HlsRenditionInfo(
                        type,
                        groupId,
                        renditionAttributes.GetValueOrDefault(RenditionUriAttribute)));
                    continue;
                }
                if (name != StreamTag)
                    continue;

                // The uri of a variant stream is the line that follows its tag (RFC 8216, 4.3.4.2).
                if (i + 1 == lines.Length || lines[i + 1].Text is ['#', ..])
                    throw new FormatException(
                        $"The playlist has a {StreamTag} tag without uri after it, at line {number}");

                var streamAttributes = ParseAttributeList(value, number);
                var audioGroupId = streamAttributes.GetValueOrDefault(StreamAudioAttribute);
                if (audioGroupId is not null)
                    streamAudioGroups.Add((number, audioGroupId));

                int? width = null;
                int? height = null;
                if (streamAttributes.TryGetValue(StreamResolutionAttribute, out var resolution))
                {
                    // A resolution is a decimal resolution: width, 'x', height (RFC 8216, 4.2).
                    var sizes = resolution.Split('x');
                    if (sizes.Length != 2 ||
                        !int.TryParse(sizes[0], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedWidth) ||
                        !int.TryParse(sizes[1], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedHeight))
                        throw new FormatException(
                            $"The playlist has an invalid {StreamResolutionAttribute}, at line {number}");
                    width = parsedWidth;
                    height = parsedHeight;
                }

                streams.Add(new HlsStreamInfo(
                    lines[++i].Text,
                    width,
                    height,
                    streamAttributes.GetValueOrDefault(StreamCodecsAttribute),
                    audioGroupId));
            }

            /* The audio group of a variant stream is the one of audio renditions of the playlist, before or after the
             * stream (RFC 8216, 4.3.4.2). */
            foreach (var (lineNumber, groupId) in streamAudioGroups)
                if (!renditions.Any(r => r.Type == HlsRenditionType.Audio && r.GroupId == groupId))
                    throw new FormatException(
                        $"The playlist has a {StreamTag} tag of an undeclared audio group, at line {lineNumber}");

            masterPlaylist = streams.Count > 0 ? new HlsMasterPlaylist(streams.ToArray(), renditions.ToArray()) : null;
            return masterPlaylist is not null;
        }

        // Helpers.
        /// <summary>
        /// Check a byte range (RFC 8216, 4.3.2.2): its length, and optionally '@' and the offset of its start, each a
        /// decimal integer
        /// </summary>
        private static bool IsByteRange(string byteRange) =>
            byteRange.Split(ByteRangeOffsetSeparator) is { Length: 1 or 2 } parts &&
            parts.All(part => ulong.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _));

        /// <summary>
        /// Read an attribute list (RFC 8216, 4.2): comma separated attributes, each a name, '=' and a value. A value
        /// is a quoted string, which can hold commas, or runs to the next comma.
        /// </summary>
        /// <returns>The values by attribute name, without quotes</returns>
        private static Dictionary<string, string> ParseAttributeList(string attributeList, int lineNumber)
        {
            Dictionary<string, string> attributes = new(StringComparer.Ordinal);
            var position = 0;
            while (position < attributeList.Length)
            {
                var nameLength = attributeList.AsSpan(position).IndexOf('=');
                var nameEnd = position + nameLength;
                var name = nameLength < 0 ? "" : attributeList[position..nameEnd];
                if (name.Length == 0 || !name.All(c => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-'))
                    throw new FormatException($"The playlist has an invalid attribute list, at line {lineNumber}");

                string attributeValue;
                int valueEnd;
                if (nameEnd + 1 < attributeList.Length && attributeList[nameEnd + 1] == '"')
                {
                    var valueLength = attributeList.AsSpan(nameEnd + 2).IndexOf('"');
                    if (valueLength < 0)
                        throw new FormatException($"The playlist has an invalid attribute list, at line {lineNumber}");
                    var quoteEnd = nameEnd + 2 + valueLength;
                    attributeValue = attributeList[(nameEnd + 2)..quoteEnd];
                    valueEnd = quoteEnd + 1;
                }
                else
                {
                    var valueLength = attributeList.AsSpan(nameEnd + 1).IndexOf(',');
                    valueEnd = valueLength < 0 ? attributeList.Length : nameEnd + 1 + valueLength;
                    attributeValue = attributeList[(nameEnd + 1)..valueEnd];
                }

                //a comma separates the value from the next attribute
                if (valueEnd < attributeList.Length && attributeList[valueEnd] != ',')
                    throw new FormatException($"The playlist has an invalid attribute list, at line {lineNumber}");
                position = valueEnd + 1;

                //an attribute name is unique in its list (RFC 8216, 4.2): the first is read
                attributes.TryAdd(name, attributeValue);
            }

            return attributes;
        }

        /// <summary>
        /// Read the lines of a playlist that carry something: its tags and its uris, after its header
        /// </summary>
        /// <returns>The lines without the surrounding whitespace, each with its number in the text</returns>
        private static (int Number, string Text)[] ReadLines(string playlistText)
        {
            var lines = playlistText
                .TrimStart(ByteOrderMark)
                .Split('\n')
                .Select((line, index) => (Number: index + 1, Text: line.Trim()))
                .Where(line => line.Text.Length > 0)
                .ToArray();

            // A playlist starts with its header (RFC 8216, 4.3.1.1).
            if (lines.Length == 0 || lines[0].Text != HeaderTag)
                throw new FormatException($"The playlist doesn't start with {HeaderTag}");

            // A line that starts with '#' and not with "#EXT" is a comment (RFC 8216, 4.1).
            return lines[1..]
                .Where(line => line.Text is not ['#', ..] || line.Text.StartsWith(TagPrefix, StringComparison.Ordinal))
                .ToArray();
        }

        private static (string Name, string Value) SplitTag(string tagLine)
        {
            var separatorIndex = tagLine.IndexOf(':', StringComparison.Ordinal);
            return separatorIndex < 0 ?
                (tagLine, "") :
                (tagLine[..separatorIndex], tagLine[(separatorIndex + 1)..]);
        }
    }
}
