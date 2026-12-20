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
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.Video.Serialization
{
    /// <summary>
    /// Reads HLS playlists (RFC 8216) as the video tools need them: the variant streams, the i-frame streams and the
    /// renditions of a master playlist, and the segments of a media playlist. The other tags are ignored.
    /// </summary>
    internal static class HlsPlaylistParser
    {
        // Consts.
        private const char ByteRangeOffsetSeparator = '@';
        private const string EndTag = "#EXT-X-ENDLIST";
        private const string HeaderTag = "#EXTM3U";
        private const string IFrameStreamTag = "#EXT-X-I-FRAME-STREAM-INF";
        private const string IFrameStreamUriAttribute = "URI";
        private const string KeyMethodAttribute = "METHOD";
        private const string KeyMethodNone = "NONE";
        private const string KeyTag = "#EXT-X-KEY";
        private const string MapByteRangeAttribute = "BYTERANGE";
        private const string MapTag = "#EXT-X-MAP";
        private const string MapUriAttribute = "URI";
        private const string RenditionDefaultAttribute = "DEFAULT";
        private const string RenditionGroupIdAttribute = "GROUP-ID";
        private const string RenditionLanguageAttribute = "LANGUAGE";
        private const string RenditionNameAttribute = "NAME";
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

        // Fields.
        /// <summary>
        /// The codecs of an audio stream, as a CODECS attribute names them before their parameters (RFC 6381): the
        /// audio formats that an HLS stream carries. A codec out of the list is not taken as audio
        /// </summary>
        private static readonly string[] AudioCodecs = ["ac-3", "ac-4", "alac", "ec-3", "flac", "mp3", "mp4a", "opus"];

        // Static methods.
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
            var lines = ReadLines(playlistText);

            List<HlsStreamInfo> iFrameStreams = [];
            List<HlsRenditionInfo> renditions = [];
            List<(int LineNumber, string Uri, (int Width, int Height)? Resolution, string? Codecs, string? AudioGroupId)>
                streams = [];
            for (var i = 0; i < lines.Count; i++)
            {
                var (number, _, text) = lines[i];
                var (name, value) = SplitTag(text);

                if (name == RenditionTag)
                {
                    /* A rendition is its type, its group and the uri of its media playlist, which a rendition whose
                     * media is in the variant streams doesn't have (RFC 8216, 4.3.4.1). Its name is required there,
                     * but a player doesn't need it, and a playlist without is read. */
                    var renditionAttributes = ParseAttributeList(value, number);
                    var type = renditionAttributes.GetValueOrDefault(RenditionTypeAttribute).Value switch
                    {
                        "AUDIO" => HlsRenditionType.Audio,
                        "CLOSED-CAPTIONS" => HlsRenditionType.ClosedCaptions,
                        "SUBTITLES" => HlsRenditionType.Subtitles,
                        "VIDEO" => HlsRenditionType.Video,
                        _ => throw new FormatException(
                            $"The playlist has a {RenditionTag} tag without a valid {RenditionTypeAttribute}, at line {number}")
                    };
                    var groupId = renditionAttributes.GetValueOrDefault(RenditionGroupIdAttribute).Value ??
                        throw new FormatException(
                            $"The playlist has a {RenditionTag} tag without {RenditionGroupIdAttribute}, at line {number}");

                    renditions.Add(new HlsRenditionInfo(
                        type,
                        groupId,
                        renditionAttributes.GetValueOrDefault(RenditionNameAttribute).Value,
                        renditionAttributes.GetValueOrDefault(RenditionLanguageAttribute).Value,
                        renditionAttributes.GetValueOrDefault(RenditionDefaultAttribute).Value == "YES",
                        renditionAttributes.GetValueOrDefault(RenditionUriAttribute).Value));
                    continue;
                }

                if (name == IFrameStreamTag)
                {
                    // The uri of an i-frame stream is an attribute of its tag, with no line after it (RFC 8216, 4.3.4.3).
                    var iFrameStreamAttributes = ParseAttributeList(value, number);
                    var iFrameStreamResolution = ParseResolution(iFrameStreamAttributes, number);

                    iFrameStreams.Add(new HlsStreamInfo(
                        iFrameStreamAttributes.GetValueOrDefault(IFrameStreamUriAttribute).Value ??
                            throw new FormatException(
                                $"The playlist has a {IFrameStreamTag} tag without {IFrameStreamUriAttribute}, at line {number}"),
                        iFrameStreamResolution?.Width,
                        iFrameStreamResolution?.Height,
                        iFrameStreamAttributes.GetValueOrDefault(StreamCodecsAttribute).Value,
                        null,
                        false));
                    continue;
                }

                if (name != StreamTag)
                    continue;

                // The uri of a variant stream is the line that follows its tag (RFC 8216, 4.3.4.2).
                if (i + 1 == lines.Count || lines[i + 1].Text is ['#', ..])
                    throw new FormatException(
                        $"The playlist has a {StreamTag} tag without uri after it, at line {number}");

                var streamAttributes = ParseAttributeList(value, number);
                streams.Add((
                    number,
                    lines[++i].Text,
                    ParseResolution(streamAttributes, number),
                    streamAttributes.GetValueOrDefault(StreamCodecsAttribute).Value,
                    streamAttributes.GetValueOrDefault(StreamAudioAttribute).Value));
            }

            /* The audio group of a variant stream is the one of audio renditions of the playlist, before or after the
             * stream (RFC 8216, 4.3.4.2). */
            foreach (var (lineNumber, _, _, _, audioGroupId) in streams)
                if (audioGroupId is not null &&
                    !renditions.Any(r => r.Type == HlsRenditionType.Audio && r.GroupId == audioGroupId))
                    throw new FormatException(
                        $"The playlist has a {StreamTag} tag of an undeclared audio group, at line {lineNumber}");

            /* A stream that declares a resolution has a video. One that declares none has the audio alone when it
             * tells it: with its codecs, all audio ones, or with its playlist, the one of an audio rendition, as a
             * player with a slow connection falls back on the audio the variants share. */
            masterPlaylist = streams.Count > 0 ?
                new HlsMasterPlaylist(
                    streams.Select(s => new HlsStreamInfo(
                            s.Uri,
                            s.Resolution?.Width,
                            s.Resolution?.Height,
                            s.Codecs,
                            s.AudioGroupId,
                            s.Resolution is null && (
                                s.Codecs?.Split(',').All(codec => AudioCodecs.Contains(
                                    codec.Trim().Split('.')[0],
                                    StringComparer.OrdinalIgnoreCase)) == true ||
                                renditions.Any(r => r.Type == HlsRenditionType.Audio && r.Uri == s.Uri))))
                        .ToArray(),
                    iFrameStreams.ToArray(),
                    renditions.ToArray()) :
                null;
            return masterPlaylist is not null;
        }

        /// <summary>
        /// Read a media playlist: a playlist that lists its segments
        /// </summary>
        /// <param name="playlistText">The text of the playlist</param>
        /// <param name="mediaPlaylist">The media playlist, null when the playlist lists variant streams</param>
        /// <returns>True when the playlist is a media playlist</returns>
        /// <exception cref="FormatException">The text is not a valid playlist</exception>
        public static bool TryParseMediaPlaylist(
            string playlistText,
            [NotNullWhen(true)] out HlsMediaPlaylist? mediaPlaylist)
        {
            // The variant streams are of a master playlist, which lists no segment (RFC 8216, 4.3.4).
            var lines = ReadLines(playlistText);
            if (lines.Any(line => SplitTag(line.Text).Name == StreamTag))
            {
                mediaPlaylist = null;
                return false;
            }

            // A byte range is a part of its file, which is listed whole. The keys are not files of the stream.
            var hasByteRanges = false;
            string? initializationSectionUri = null;
            var isEncrypted = false;
            var isEnded = false;
            var isKeyInUse = false;
            List<(string Uri, int Position)> listedFiles = [];
            (TimeSpan Duration, int LineNumber)? segmentDuration = null;
            List<HlsMediaSegment> segments = [];
            var totalDuration = TimeSpan.Zero;
            foreach (var (number, position, text) in lines)
            {
                // A segment is its duration tag, and the uri that follows it (RFC 8216, 4.3.2.1).
                if (text is not ['#', ..])
                {
                    if (segmentDuration is null)
                        throw new FormatException(
                            $"The playlist has a segment uri without {SegmentDurationTag} before it, at line {number}");
                    segments.Add(new HlsMediaSegment(text, segmentDuration.Value.Duration, initializationSectionUri));
                    segmentDuration = null;
                    isEncrypted |= isKeyInUse;
                    listedFiles.Add((text, position));
                    continue;
                }

                var (name, value) = SplitTag(text);
                switch (name)
                {
                    case EndTag:
                        isEnded = true;
                        break;

                    case KeyTag:
                        /* A key is of the segments and of the initialization sections that follow it, up to the next one.
                         * The method NONE is the end of the encryption (RFC 8216, 4.3.2.4). */
                        isKeyInUse = (ParseAttributeList(value, number).GetValueOrDefault(KeyMethodAttribute).Value ??
                            throw new FormatException(
                                $"The playlist has a {KeyTag} tag without {KeyMethodAttribute}, at line {number}")) != KeyMethodNone;
                        break;

                    case MapTag:
                        /* A media initialization section is the URI attribute of its tag, and the BYTERANGE one, when
                         * present, is the part of that file holding it. It is of the segments that follow it, up to the
                         * next one (RFC 8216, 4.3.2.5). */
                        var attributes = ParseAttributeList(value, number);
                        (initializationSectionUri, var uriPosition) = attributes.GetValueOrDefault(MapUriAttribute);
                        if (initializationSectionUri is null)
                            throw new FormatException(
                                $"The playlist has a {MapTag} tag without {MapUriAttribute}, at line {number}");
                        if (attributes.TryGetValue(MapByteRangeAttribute, out var mapByteRange))
                        {
                            if (!IsByteRange(mapByteRange.Value))
                                throw new FormatException($"The playlist has an invalid byte range, at line {number}");
                            hasByteRanges = true;
                        }
                        isEncrypted |= isKeyInUse;
                        listedFiles.Add((initializationSectionUri, position + text.Length - value.Length + uriPosition));
                        break;

                    case SegmentByteRangeTag:
                        if (!IsByteRange(value))
                            throw new FormatException($"The playlist has an invalid byte range, at line {number}");
                        hasByteRanges = true;
                        break;

                    case SegmentDurationTag:
                        // The duration, in seconds, and after a comma the title of the segment (RFC 8216, 4.3.2.1).
                        if (!decimal.TryParse(
                                value.Split(',')[0],
                                NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
                                CultureInfo.InvariantCulture,
                                out var seconds) ||
                            seconds > (TimeSpan.MaxValue - totalDuration).Ticks / TimeSpan.TicksPerSecond)
                            throw new FormatException($"The playlist has an invalid segment duration, at line {number}");
                        segmentDuration = (TimeSpan.FromTicks((long)(seconds * TimeSpan.TicksPerSecond)), number);
                        totalDuration += segmentDuration.Value.Duration;
                        break;
                }
            }

            if (segmentDuration is not null)
                throw new FormatException(
                    $"The playlist has a {SegmentDurationTag} tag without segment uri after it, at line {segmentDuration.Value.LineNumber}");

            mediaPlaylist = new HlsMediaPlaylist(
                playlistText,
                listedFiles.ToArray(),
                segments.ToArray(),
                hasByteRanges,
                isEncrypted,
                isEnded);
            return true;
        }

        /// <summary>
        /// Read the text of a playlist. What is not a playlist can be large, as a video: only its start is read
        /// </summary>
        /// <param name="stream">The content of the file</param>
        /// <param name="cancellationToken">The cancellation token</param>
        /// <returns>The text, null when the content doesn't start as a playlist</returns>
        public static async Task<string?> TryReadTextAsync(Stream stream, CancellationToken cancellationToken)
        {
            // A playlist is in UTF-8, and its first line is its header (RFC 8216, 4 and 4.3.1.1).
            using var reader = new StreamReader(stream, Encoding.UTF8, false, leaveOpen: true);
            var start = new char[HeaderTag.Length + 1];
            var startLength = await reader.ReadBlockAsync(start, cancellationToken).ConfigureAwait(false);
            if (!start.AsSpan(0, startLength).TrimEnd().SequenceEqual(HeaderTag))
                return null;

            return new string(start, 0, startLength) +
                await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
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
        /// <returns>The values by attribute name, without quotes, each with its position in the list</returns>
        private static Dictionary<string, (string Value, int Position)> ParseAttributeList(
            string attributeList,
            int lineNumber)
        {
            Dictionary<string, (string Value, int Position)> attributes = new(StringComparer.Ordinal);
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
                int valueStart;
                if (nameEnd + 1 < attributeList.Length && attributeList[nameEnd + 1] == '"')
                {
                    valueStart = nameEnd + 2;
                    var valueLength = attributeList.AsSpan(valueStart).IndexOf('"');
                    if (valueLength < 0)
                        throw new FormatException($"The playlist has an invalid attribute list, at line {lineNumber}");
                    var quoteEnd = valueStart + valueLength;
                    attributeValue = attributeList[valueStart..quoteEnd];
                    valueEnd = quoteEnd + 1;
                }
                else
                {
                    valueStart = nameEnd + 1;
                    var valueLength = attributeList.AsSpan(valueStart).IndexOf(',');
                    valueEnd = valueLength < 0 ? attributeList.Length : valueStart + valueLength;
                    attributeValue = attributeList[valueStart..valueEnd];
                }

                //a comma separates the value from the next attribute
                if (valueEnd < attributeList.Length && attributeList[valueEnd] != ',')
                    throw new FormatException($"The playlist has an invalid attribute list, at line {lineNumber}");
                position = valueEnd + 1;

                //an attribute name is unique in its list (RFC 8216, 4.2): the first is read
                attributes.TryAdd(name, (attributeValue, valueStart));
            }

            return attributes;
        }

        /// <summary>
        /// Read the resolution of a stream from its attributes: a decimal resolution, width, 'x' and height (RFC 8216,
        /// 4.2)
        /// </summary>
        /// <returns>The resolution, null when the stream declares none</returns>
        private static (int Width, int Height)? ParseResolution(
            Dictionary<string, (string Value, int Position)> streamAttributes,
            int lineNumber)
        {
            if (!streamAttributes.TryGetValue(StreamResolutionAttribute, out var resolution))
                return null;

            var sizes = resolution.Value.Split('x');
            if (sizes.Length != 2 ||
                !int.TryParse(sizes[0], NumberStyles.None, CultureInfo.InvariantCulture, out var width) ||
                !int.TryParse(sizes[1], NumberStyles.None, CultureInfo.InvariantCulture, out var height))
                throw new FormatException(
                    $"The playlist has an invalid {StreamResolutionAttribute}, at line {lineNumber}");

            return (width, height);
        }

        /// <summary>
        /// Read the lines of a playlist that carry something: its tags and its uris
        /// </summary>
        /// <returns>The lines without the surrounding whitespace, each with its number and its position in the text</returns>
        private static List<(int Number, int Position, string Text)> ReadLines(string playlistText)
        {
            List<(int Number, int Position, string Text)> lines = [];
            var lineNumber = 0;
            var linePosition = 0;
            foreach (var line in playlistText.Split('\n'))
            {
                // A line that starts with '#' and not with "#EXT" is a comment (RFC 8216, 4.1).
                lineNumber++;
                var text = line.Trim();
                if (text.Length > 0 && (text[0] != '#' || text.StartsWith(TagPrefix, StringComparison.Ordinal)))
                    lines.Add((lineNumber, linePosition + line.Length - line.TrimStart().Length, text));
                linePosition += line.Length + 1;
            }

            return lines;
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
