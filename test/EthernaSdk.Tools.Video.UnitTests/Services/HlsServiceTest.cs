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
using Etherna.Sdk.Tools.UniversalFiles.Extensions;
using Etherna.Sdk.Tools.Video.Models;
using Etherna.SwarmSdk;
using Etherna.SwarmSdk.Hashing;
using Etherna.SwarmSdk.Hashing.Postage;
using Etherna.SwarmSdk.Manifest;
using Etherna.SwarmSdk.Models;
using Etherna.SwarmSdk.Stores;
using Moq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Etherna.Sdk.Tools.Video.Services
{
    public sealed class HlsServiceTest : IDisposable
    {
        // Consts.
        private const string MasterPlaylistText =
            """
            #EXTM3U
            #EXT-X-VERSION:3
            #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720
            720p/playlist.m3u8
            #EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=640x360
            360p/playlist.m3u8
            """;
        private const string MediaPlaylistText =
            """
            #EXTM3U
            #EXT-X-VERSION:3
            #EXT-X-TARGETDURATION:10
            #EXTINF:9.009,
            segment0.ts
            #EXTINF:3.003,
            segment1.ts
            #EXT-X-ENDLIST
            """;

        //the output of FFmpeg 9.1 for an audio alone, with -hls_segment_type fmp4, "-hls_flags single_file" and
        //"-var_stream_map 'a:0,agroup:audio,default:yes,name:audio'": a stream with the audio alone, whose playlist is
        //the one of its audio rendition too, and a single media file that the playlist lists by its parts
        private static readonly (string Path, string Content)[] FFmpegAudioOnlyEncodingFiles =
        [
            ("master.m3u8",
                """
                #EXTM3U
                #EXT-X-VERSION:7
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="group_audio",NAME="audio_0",DEFAULT=YES,CHANNELS="2",URI="audio/playlist.m3u8"
                #EXT-X-STREAM-INF:BANDWIDTH=129679,AVERAGE-BANDWIDTH=129583,CODECS="mp4a.40.2",AUDIO="group_audio"
                audio/playlist.m3u8

                """),
            ("audio/playlist.m3u8",
                """
                #EXTM3U
                #EXT-X-VERSION:7
                #EXT-X-TARGETDURATION:6
                #EXT-X-MEDIA-SEQUENCE:0
                #EXT-X-PLAYLIST-TYPE:VOD
                #EXT-X-MAP:URI="playlist.m4s",BYTERANGE="765@0"
                #EXTINF:6.013968,
                #EXT-X-BYTERANGE:97157@765
                playlist.m4s
                #EXTINF:5.990748,
                #EXT-X-BYTERANGE:96913@97922
                playlist.m4s
                #EXT-X-ENDLIST

                """),
            ("audio/playlist.m4s", "initialization section and segments of the audio")
        ];

        //the output of FFmpeg 9.1 with -hls_segment_type fmp4: two AV1 variants, and an H.264 one at the height of the
        //lower, each stream with its initialization section beside its segments. The files follow the order of the
        //encoding: the master playlist, then each stream playlist with the files it lists
        private static readonly (string Path, string Content)[] FFmpegFmp4EncodingFiles =
        [
            ("master.m3u8",
                """
                #EXTM3U
                #EXT-X-VERSION:7
                #EXT-X-STREAM-INF:BANDWIDTH=3284778,AVERAGE-BANDWIDTH=3237578,RESOLUTION=1280x720,CODECS="av01.0.05M.08,mp4a.40.2"
                720p/playlist.m3u8

                #EXT-X-STREAM-INF:BANDWIDTH=518349,AVERAGE-BANDWIDTH=443092,RESOLUTION=640x360,CODECS="av01.0.01M.08,mp4a.40.2"
                360p/playlist.m3u8

                #EXT-X-STREAM-INF:BANDWIDTH=461108,AVERAGE-BANDWIDTH=461108,RESOLUTION=640x360,CODECS="avc1.64001e,mp4a.40.2"
                360p-avc1/playlist.m3u8


                """),
            ("720p/playlist.m3u8",
                """
                #EXTM3U
                #EXT-X-VERSION:7
                #EXT-X-TARGETDURATION:5
                #EXT-X-MEDIA-SEQUENCE:0
                #EXT-X-PLAYLIST-TYPE:VOD
                #EXT-X-MAP:URI="init_0.mp4"
                #EXTINF:5.366667,
                0.m4s
                #EXTINF:0.633333,
                1.m4s
                #EXT-X-ENDLIST

                """),
            ("720p/init_0.mp4", "initialization section of 720p"),
            ("720p/0.m4s", "segment 0 of 720p, the longer"),
            ("720p/1.m4s", "segment 1 of 720p"),
            ("360p/playlist.m3u8",
                """
                #EXTM3U
                #EXT-X-VERSION:7
                #EXT-X-TARGETDURATION:5
                #EXT-X-MEDIA-SEQUENCE:0
                #EXT-X-PLAYLIST-TYPE:VOD
                #EXT-X-MAP:URI="init_1.mp4"
                #EXTINF:5.366667,
                0.m4s
                #EXTINF:0.633333,
                1.m4s
                #EXT-X-ENDLIST

                """),
            ("360p/init_1.mp4", "initialization section of 360p"),
            ("360p/0.m4s", "segment 0 of 360p"),
            ("360p/1.m4s", "segment 1 of 360p, the shorter one"),
            ("360p-avc1/playlist.m3u8",
                """
                #EXTM3U
                #EXT-X-VERSION:7
                #EXT-X-TARGETDURATION:6
                #EXT-X-MEDIA-SEQUENCE:0
                #EXT-X-PLAYLIST-TYPE:VOD
                #EXT-X-MAP:URI="init_2.mp4"
                #EXTINF:6.000000,
                0.m4s
                #EXT-X-ENDLIST

                """),
            ("360p-avc1/init_2.mp4", "initialization section of 360p in H.264"),
            ("360p-avc1/0.m4s", "segment 0 of 360p in H.264")
        ];

        //the output of FFmpeg 9.1 with -hls_segment_type fmp4 and the audio in a rendition of its own, that the
        //variants share: "-var_stream_map 'a:0,agroup:aac,default:yes,name:audio v:0,agroup:aac,name:720p ...'". The
        //files follow the order of the encoding: the master playlist, the variants, then the audio rendition
        private static readonly (string Path, string Content)[] FFmpegFmp4SharedAudioEncodingFiles =
        [
            ("master.m3u8",
                """
                #EXTM3U
                #EXT-X-VERSION:7
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="group_aac",NAME="audio_0",DEFAULT=YES,CHANNELS="1",URI="audio/playlist.m3u8"
                #EXT-X-STREAM-INF:BANDWIDTH=3092438,AVERAGE-BANDWIDTH=3092438,RESOLUTION=1280x720,CODECS="avc1.64001f,mp4a.40.2",AUDIO="group_aac"
                720p/playlist.m3u8

                #EXT-X-STREAM-INF:BANDWIDTH=390438,AVERAGE-BANDWIDTH=390438,RESOLUTION=640x360,CODECS="avc1.64001e,mp4a.40.2",AUDIO="group_aac"
                360p/playlist.m3u8

                """),
            ("720p/playlist.m3u8",
                """
                #EXTM3U
                #EXT-X-VERSION:7
                #EXT-X-TARGETDURATION:6
                #EXT-X-MEDIA-SEQUENCE:0
                #EXT-X-PLAYLIST-TYPE:VOD
                #EXT-X-MAP:URI="init_1.mp4"
                #EXTINF:6.000000,
                0.m4s
                #EXT-X-ENDLIST

                """),
            ("720p/init_1.mp4", "initialization section of 720p, without audio"),
            ("720p/0.m4s", "segment 0 of 720p, without audio"),
            ("360p/playlist.m3u8",
                """
                #EXTM3U
                #EXT-X-VERSION:7
                #EXT-X-TARGETDURATION:6
                #EXT-X-MEDIA-SEQUENCE:0
                #EXT-X-PLAYLIST-TYPE:VOD
                #EXT-X-MAP:URI="init_2.mp4"
                #EXTINF:6.000000,
                0.m4s
                #EXT-X-ENDLIST

                """),
            ("360p/init_2.mp4", "initialization section of 360p"),
            ("360p/0.m4s", "segment 0 of 360p"),
            ("audio/playlist.m3u8",
                """
                #EXTM3U
                #EXT-X-VERSION:7
                #EXT-X-TARGETDURATION:4
                #EXT-X-MEDIA-SEQUENCE:0
                #EXT-X-PLAYLIST-TYPE:VOD
                #EXT-X-MAP:URI="init_0.mp4"
                #EXTINF:4.017052,
                0.m4s
                #EXTINF:2.006168,
                1.m4s
                #EXT-X-ENDLIST

                """),
            ("audio/init_0.mp4", "initialization section of the audio"),
            ("audio/0.m4s", "segment 0 of the audio, the longer"),
            ("audio/1.m4s", "segment 1 of the audio")
        ];

        // Classes.
        public class ParseMasterPlaylistTestElement(
            string masterPlaylistText,
            (string Uri, int Width, int Height)[] expectedStreams)
        {
            public string MasterPlaylistText { get; } = masterPlaylistText;
            public (string Uri, int Width, int Height)[] ExpectedStreams { get; } = expectedStreams;
        }

        public class ParseStreamPlaylistTestElement(
            string streamPlaylistText,
            string[] expectedFiles)
        {
            public string StreamPlaylistText { get; } = streamPlaylistText;
            public string[] ExpectedFiles { get; } = expectedFiles;
        }

        /// <summary>
        /// A content that counts the bytes read of it
        /// </summary>
        private sealed class CountedReadStream(byte[] content) : MemoryStream(content)
        {
            // Properties.
            public long ReadBytes { get; private set; }

            // Methods.
            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                var readBytes = Read(buffer.Span);
                ReadBytes += readBytes;
                return ValueTask.FromResult(readBytes);
            }
        }

        /// <summary>
        /// A file whose content is read only as a stream
        /// </summary>
        private sealed class StreamUFile(UUri fileUri, Func<Stream> openStream) : UFile(fileUri)
        {
            // Protected methods.
            protected override Task<(bool Result, (byte[] ByteArray, Encoding? Encoding)? ContentCache)> ExistsAsync(
                UUri absoluteUri,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException();

            protected override Task<(long Result, (byte[] ByteArray, Encoding? Encoding)? ContentCache)> GetByteSizeAsync(
                UUri absoluteUri,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException();

            protected override Task<(byte[] ByteArray, Encoding? Encoding)> ReadToByteArrayAsync(
                UUri absoluteUri,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException();

            protected override Task<(Stream Stream, Encoding? Encoding)> ReadToStreamAsync(
                UUri absoluteUri,
                CancellationToken cancellationToken) =>
                Task.FromResult<(Stream, Encoding?)>((openStream(), null));

            protected override Task<string?> TryGetFileNameAsync(
                UUri absoluteUri,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException();
        }

        private sealed class StubHttpMessageHandler(IReadOnlyDictionary<string, string> files)
            : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken) =>
                Task.FromResult(files.TryGetValue(request.RequestUri!.ToString(), out var content) ?
                    new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content), RequestMessage = request } :
                    new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
        }

        // Data.
        public static IEnumerable<object[]> ParseMasterPlaylistTests
        {
            get
            {
                var tests = new List<ParseMasterPlaylistTestElement>
                {
                    //several streams, in document order
                    new("""
                        #EXTM3U
                        #EXT-X-VERSION:3
                        #EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=640x360
                        360p/playlist.m3u8
                        #EXT-X-STREAM-INF:BANDWIDTH=5000000,RESOLUTION=1920x1080
                        1080p/playlist.m3u8
                        #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720
                        720p/playlist.m3u8
                        """,
                        [("360p/playlist.m3u8", 640, 360), ("1080p/playlist.m3u8", 1920, 1080), ("720p/playlist.m3u8", 1280, 720)]),

                    //attributes in any order
                    new("""
                        #EXTM3U
                        #EXT-X-STREAM-INF:RESOLUTION=1280x720,BANDWIDTH=2149280
                        720p/playlist.m3u8
                        #EXT-X-STREAM-INF:BANDWIDTH=1000000,FRAME-RATE=30.000,RESOLUTION=640x360
                        360p/playlist.m3u8
                        """,
                        [("720p/playlist.m3u8", 1280, 720), ("360p/playlist.m3u8", 640, 360)]),

                    //a repeated attribute, of which the first is read
                    new("""
                        #EXTM3U
                        #EXT-X-STREAM-INF:RESOLUTION=1280x720,BANDWIDTH=2149280,RESOLUTION=640x360
                        720p/playlist.m3u8
                        """,
                        [("720p/playlist.m3u8", 1280, 720)]),

                    //quoted values containing commas, before the resolution
                    new("""
                        #EXTM3U
                        #EXT-X-STREAM-INF:BANDWIDTH=2149280,CODECS="avc1.64001f,mp4a.40.2",RESOLUTION=1280x720
                        720p/playlist.m3u8
                        """,
                        [("720p/playlist.m3u8", 1280, 720)]),

                    //unknown attributes and unknown tags are ignored
                    new("""
                        #EXTM3U
                        #EXT-X-INDEPENDENT-SEGMENTS
                        #EXT-X-SESSION-DATA:DATA-ID="com.example.title",VALUE="A title, with a comma"
                        #EXT-X-FUTURE-TAG:FUTURE-ATTRIBUTE=1
                        #EXT-X-STREAM-INF:BANDWIDTH=2149280,X-CUSTOM="a,b=c",HDCP-LEVEL=NONE,RESOLUTION=1280x720,SCORE=1.5
                        720p/playlist.m3u8
                        """,
                        [("720p/playlist.m3u8", 1280, 720)]),

                    //blank lines, comment lines and CRLF line endings
                    new(string.Join(
                            "\r\n",
                            "#EXTM3U",
                            "",
                            "# a comment",
                            "#EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720",
                            "720p/playlist.m3u8",
                            "",
                            "# a comment",
                            "#EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=640x360",
                            "360p/playlist.m3u8",
                            ""),
                        [("720p/playlist.m3u8", 1280, 720), ("360p/playlist.m3u8", 640, 360)]),

                    //blank lines and comment lines between a tag and its uri
                    new("""
                        #EXTM3U
                        #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720

                        720p/playlist.m3u8
                        #EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=640x360
                        # a comment
                        360p/playlist.m3u8
                        """,
                        [("720p/playlist.m3u8", 1280, 720), ("360p/playlist.m3u8", 640, 360)]),

                    //leading and trailing whitespace
                    new(string.Join(
                            "\n",
                            "#EXTM3U ",
                            "  #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720\t",
                            "\t720p/playlist.m3u8  "),
                        [("720p/playlist.m3u8", 1280, 720)]),

                    //a byte order mark before the header
                    new("\uFEFF" + MasterPlaylistText,
                        [("720p/playlist.m3u8", 1280, 720), ("360p/playlist.m3u8", 640, 360)]),

                    //relative uris with subdirectories
                    new("""
                        #EXTM3U
                        #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720
                        streams/hd/720p.m3u8
                        """,
                        [("streams/hd/720p.m3u8", 1280, 720)]),

                    //the renditions without uri have their media in the variant streams
                    new("""
                        #EXTM3U
                        #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="audio",NAME="English",DEFAULT=YES,LANGUAGE="en"
                        #EXT-X-MEDIA:TYPE=CLOSED-CAPTIONS,GROUP-ID="cc",NAME="English",INSTREAM-ID="CC1"
                        #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720,AUDIO="audio",CLOSED-CAPTIONS="cc"
                        720p/playlist.m3u8
                        """,
                        [("720p/playlist.m3u8", 1280, 720)])
                };

                return tests.Select(t => new object[] { t });
            }
        }

        public static IEnumerable<object[]> ParseStreamPlaylistTests
        {
            get
            {
                var tests = new List<ParseStreamPlaylistTestElement>
                {
                    //segments in order, with and without title
                    new("""
                        #EXTM3U
                        #EXT-X-TARGETDURATION:10
                        #EXTINF:9.009,The first segment
                        z.ts
                        #EXTINF:9.009,
                        a.ts
                        #EXTINF:3,
                        m.ts
                        #EXT-X-ENDLIST
                        """,
                        ["z.ts", "a.ts", "m.ts"]),

                    //relative uris with subdirectories
                    new("""
                        #EXTM3U
                        #EXT-X-TARGETDURATION:10
                        #EXTINF:9.009,
                        segments/0.ts
                        #EXTINF:3.003,
                        segments/1.ts
                        #EXT-X-ENDLIST
                        """,
                        ["segments/0.ts", "segments/1.ts"]),

                    //byte ranges of a single file, which is listed once (FFmpeg with -hls_flags single_file)
                    new("""
                        #EXTM3U
                        #EXT-X-VERSION:4
                        #EXT-X-TARGETDURATION:8
                        #EXT-X-MEDIA-SEQUENCE:0
                        #EXT-X-PLAYLIST-TYPE:VOD
                        #EXTINF:8.333333,
                        #EXT-X-BYTERANGE:3443596@0
                        playlist.ts
                        #EXTINF:5.666667,
                        #EXT-X-BYTERANGE:2302248@3443596
                        playlist.ts
                        #EXT-X-ENDLIST
                        """,
                        ["playlist.ts"]),

                    //discontinuities
                    new("""
                        #EXTM3U
                        #EXT-X-TARGETDURATION:10
                        #EXTINF:9.009,
                        0.ts
                        #EXT-X-DISCONTINUITY
                        #EXTINF:9.009,
                        ad/0.ts
                        #EXT-X-DISCONTINUITY
                        #EXTINF:3.003,
                        1.ts
                        #EXT-X-ENDLIST
                        """,
                        ["0.ts", "ad/0.ts", "1.ts"]),

                    //a key on every segment (FFmpeg with -hls_key_info_file): every segment is listed, the key is not
                    //a file of the stream
                    new("""
                        #EXTM3U
                        #EXT-X-VERSION:3
                        #EXT-X-TARGETDURATION:8
                        #EXT-X-MEDIA-SEQUENCE:0
                        #EXT-X-PLAYLIST-TYPE:VOD
                        #EXT-X-KEY:METHOD=AES-128,URI="k.key",IV=0x00000000000000000000000000000000
                        #EXTINF:8.333333,
                        playlist0.ts
                        #EXT-X-KEY:METHOD=AES-128,URI="k.key",IV=0x00000000000000000000000000000001
                        #EXTINF:5.666667,
                        playlist1.ts
                        #EXT-X-ENDLIST
                        """,
                        ["playlist0.ts", "playlist1.ts"]),

                    //key rotation, with several segments for each key
                    new("""
                        #EXTM3U
                        #EXT-X-TARGETDURATION:10
                        #EXTINF:9.009,
                        0.ts
                        #EXT-X-KEY:METHOD=AES-128,URI="keys/1.key"
                        #EXTINF:9.009,
                        1.ts
                        #EXTINF:9.009,
                        2.ts
                        #EXT-X-KEY:METHOD=AES-128,URI="keys/2.key"
                        #EXTINF:9.009,
                        3.ts
                        #EXT-X-KEY:METHOD=NONE
                        #EXTINF:3.003,
                        4.ts
                        #EXT-X-ENDLIST
                        """,
                        ["0.ts", "1.ts", "2.ts", "3.ts", "4.ts"]),

                    //a media initialization section, listed before the segments (FFmpeg with -hls_segment_type fmp4)
                    new("""
                        #EXTM3U
                        #EXT-X-VERSION:7
                        #EXT-X-TARGETDURATION:8
                        #EXT-X-MEDIA-SEQUENCE:0
                        #EXT-X-PLAYLIST-TYPE:VOD
                        #EXT-X-MAP:URI="init.mp4"
                        #EXTINF:8.333333,
                        playlist0.m4s
                        #EXTINF:5.666667,
                        playlist1.m4s
                        #EXT-X-ENDLIST
                        """,
                        ["init.mp4", "playlist0.m4s", "playlist1.m4s"]),

                    //media initialization sections in the file of the segments, and changing at the discontinuities
                    new("""
                        #EXTM3U
                        #EXT-X-VERSION:7
                        #EXT-X-TARGETDURATION:10
                        #EXT-X-MAP:URI="main.mp4",BYTERANGE="720@0"
                        #EXTINF:9.009,
                        #EXT-X-BYTERANGE:1000@720
                        main.mp4
                        #EXT-X-DISCONTINUITY
                        #EXT-X-MAP:URI="ad/init.mp4"
                        #EXTINF:3.003,
                        ad/0.m4s
                        #EXT-X-DISCONTINUITY
                        #EXT-X-MAP:URI="main.mp4",BYTERANGE="720@0"
                        #EXTINF:9.009,
                        #EXT-X-BYTERANGE:1000@1720
                        main.mp4
                        #EXT-X-ENDLIST
                        """,
                        ["main.mp4", "ad/init.mp4", "ad/0.m4s"]),

                    //byte ranges without offset: the one of an initialization section, and the one of a segment that
                    //follows the previous in its file
                    new("""
                        #EXTM3U
                        #EXT-X-VERSION:7
                        #EXT-X-TARGETDURATION:10
                        #EXT-X-MAP:URI="init.mp4",BYTERANGE="720"
                        #EXTINF:9.009,
                        #EXT-X-BYTERANGE:1000@0
                        main.m4s
                        #EXTINF:3.003,
                        #EXT-X-BYTERANGE:500
                        main.m4s
                        #EXT-X-ENDLIST
                        """,
                        ["init.mp4", "main.m4s"]),

                    //program date and time, before a segment and between its duration and its uri
                    new("""
                        #EXTM3U
                        #EXT-X-TARGETDURATION:10
                        #EXT-X-PROGRAM-DATE-TIME:2026-12-09T10:00:00.000Z
                        #EXTINF:9.009,
                        0.ts
                        #EXTINF:3.003,
                        #EXT-X-PROGRAM-DATE-TIME:2026-12-09T10:00:09.009Z
                        1.ts
                        #EXT-X-ENDLIST
                        """,
                        ["0.ts", "1.ts"]),

                    //without end list
                    new("""
                        #EXTM3U
                        #EXT-X-TARGETDURATION:10
                        #EXTINF:9.009,
                        0.ts
                        """,
                        ["0.ts"]),

                    //blank lines, comment lines and CRLF line endings
                    new(string.Join(
                            "\r\n",
                            "#EXTM3U",
                            "",
                            "# a comment",
                            "#EXT-X-TARGETDURATION:10",
                            "#EXTINF:9.009,",
                            "# a comment between the duration and the uri",
                            "",
                            "0.ts",
                            "",
                            "#EXTINF:3.003,",
                            "1.ts",
                            "#EXT-X-ENDLIST",
                            ""),
                        ["0.ts", "1.ts"]),

                    //leading and trailing whitespace
                    new(string.Join(
                            "\n",
                            "#EXTM3U ",
                            "  #EXTINF:9.009,\t",
                            "\t0.ts  ",
                            " #EXT-X-ENDLIST"),
                        ["0.ts"]),

                    //a byte order mark before the header
                    new("\uFEFF" + MediaPlaylistText,
                        ["segment0.ts", "segment1.ts"])
                };

                return tests.Select(t => new object[] { t });
            }
        }

        // Fields.
        private static readonly Dictionary<string, (int Width, int Height)?> NoStreamResolutions = [];

        private readonly string directory = Directory.CreateTempSubdirectory("hls-service-test-").FullName;
        private readonly UFileProvider uFileProvider = new(new Mock<IHttpClientFactory>().Object);

        // Methods.
        public void Dispose() => Directory.Delete(directory, true);

        // Tests.
        [Fact]
        public async Task ParseAudioVariantFromHlsStreamPlaylistFileAsync_ReadsAPlaylistAloneAsAVariantWithTheAudioAlone()
        {
            // Setup.
            //a media playlist of audio with no master playlist, as FFmpeg writes it when it is not asked for one
            var streamPlaylistFile = await BuildPlaylistFileHelper(
                FFmpegAudioOnlyEncodingFiles[1].Path,
                FFmpegAudioOnlyEncodingFiles[1].Content);
            await WriteFileHelper(FFmpegAudioOnlyEncodingFiles[2].Path, FFmpegAudioOnlyEncodingFiles[2].Content);

            // Action.
            var variant = await new HlsService(uFileProvider).ParseAudioVariantFromHlsStreamPlaylistFileAsync(
                streamPlaylistFile,
                null,
                await ParseMediaPlaylistHelper(streamPlaylistFile),
                "mp4a.40.2",
                new MemoryChunkStore(),
                TestContext.Current.CancellationToken);

            // Assert.
            //the variant has its playlist, the files that it lists and the codecs that its reader gives: it becomes an
            //encoding with the master playlist that the application writes for it
            Assert.Same(streamPlaylistFile, variant.PlaylistFile);
            Assert.Equal(["audio/playlist.m4s"], variant.MediaFiles.Select(GetRelativePathHelper));
            Assert.Equal("mp4a.40.2", variant.Codecs);
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ReadsAnEncodingOfFFmpeg()
        {
            // Setup.
            //the output of FFmpeg 9.1 with the arguments of etherna-video-importer: two variants with their audio
            foreach (var stream in new[] { "720p", "360p" })
            {
                await WriteFileHelper(
                    $"{stream}/playlist.m3u8",
                    """
                    #EXTM3U
                    #EXT-X-VERSION:3
                    #EXT-X-TARGETDURATION:8
                    #EXT-X-MEDIA-SEQUENCE:0
                    #EXT-X-PLAYLIST-TYPE:VOD
                    #EXTINF:8.333333,
                    0.ts
                    #EXTINF:5.666667,
                    1.ts
                    #EXT-X-ENDLIST

                    """);
                await WriteFileHelper($"{stream}/0.ts", "segment0");
                await WriteFileHelper($"{stream}/1.ts", "segment1");
            }

            // Action.
            var encoding = await ParseLocalMasterPlaylistHelper(
                """
                #EXTM3U
                #EXT-X-VERSION:3
                #EXT-X-STREAM-INF:BANDWIDTH=2299856,AVERAGE-BANDWIDTH=2204326,RESOLUTION=1280x720,CODECS="avc1.42c01f,mp4a.40.2"
                720p/playlist.m3u8

                #EXT-X-STREAM-INF:BANDWIDTH=734734,AVERAGE-BANDWIDTH=717193,RESOLUTION=640x360,CODECS="avc1.42c01e,mp4a.40.2"
                360p/playlist.m3u8


                """);

            // Assert.
            Assert.Equal(
                [("720p/playlist.m3u8", 1280, 720), ("360p/playlist.m3u8", 640, 360)],
                encoding.Variants.Select(v => (GetRelativePathHelper(v.EntryFile), v.Width, v.Height)));
            Assert.Equal(
                ["720p/0.ts", "720p/1.ts", "360p/0.ts", "360p/1.ts"],
                encoding.Variants.Cast<HlsVideoVariant>().SelectMany(v => v.MediaFiles).Select(GetRelativePathHelper));
            Assert.Equal(TimeSpan.FromSeconds(14), encoding.Duration);
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_HasTheDurationOfTheLongestVariant()
        {
            // Setup.
            //the audio can go on after the video
            foreach (var (stream, duration) in new[] { ("720p", "9.9"), ("360p", "10"), ("audio", "12") })
            {
                await WriteFileHelper(
                    $"{stream}/playlist.m3u8",
                    $"#EXTM3U\n#EXT-X-TARGETDURATION:12\n#EXTINF:{duration},\n0.ts\n#EXT-X-ENDLIST\n");
                await WriteFileHelper($"{stream}/0.ts", "segment0");
            }

            // Action.
            var encoding = await ParseLocalMasterPlaylistHelper(
                """
                #EXTM3U
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="audio",URI="audio/playlist.m3u8"
                #EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=640x360,AUDIO="aac"
                360p/playlist.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720,AUDIO="aac"
                720p/playlist.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=77483,CODECS="mp4a.40.2",AUDIO="aac"
                audio/playlist.m3u8
                """);

            // Assert.
            //also when the audio is a variant stream too, with the audio alone
            Assert.Single(encoding.AudioVariants);
            Assert.Equal(TimeSpan.FromSeconds(10), encoding.Duration);
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_HasTheDurationOfTheLongestAudioVariantWithoutAVideo()
        {
            // Setup.
            //two encodings of the same audio, whose durations differ by some samples, and the audio of another
            //language, a rendition that no stream has as its own
            foreach (var (stream, duration) in new[] { ("aac", "10"), ("flac", "9.9"), ("it", "12") })
            {
                await WriteFileHelper(
                    $"{stream}/playlist.m3u8",
                    $"#EXTM3U\n#EXT-X-TARGETDURATION:12\n#EXTINF:{duration},\n0.m4s\n#EXT-X-ENDLIST\n");
                await WriteFileHelper($"{stream}/0.m4s", "segment0");
            }

            // Action.
            var encoding = await ParseLocalMasterPlaylistHelper(
                """
                #EXTM3U
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="audio",NAME="Italiano",LANGUAGE="it",URI="it/playlist.m3u8"
                #EXT-X-STREAM-INF:BANDWIDTH=128000,CODECS="mp4a.40.2",AUDIO="audio"
                aac/playlist.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=900000,CODECS="flac",AUDIO="audio"
                flac/playlist.m3u8
                """);

            // Assert.
            //the renditions are not looked at, as with a video
            Assert.Equal(["mp4a.40.2", "flac"], encoding.AudioVariants.Select(v => v.Codecs));
            Assert.Single(encoding.Renditions);
            Assert.Equal(TimeSpan.FromSeconds(10), encoding.Duration);
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ReadsAnFmp4EncodingOfFFmpeg()
        {
            // Setup.
            foreach (var (path, content) in FFmpegFmp4EncodingFiles[1..])
                await WriteFileHelper(path, content);

            // Action.
            var encoding = await ParseLocalMasterPlaylistHelper(FFmpegFmp4EncodingFiles[0].Content);

            // Assert.
            //the two variants of the same resolution are told apart by their path, and by the codecs that the master
            //playlist declares for them
            Assert.Equal(
                [
                    ("720p/playlist.m3u8", 1280, 720, "av01.0.05M.08,mp4a.40.2"),
                    ("360p/playlist.m3u8", 640, 360, "av01.0.01M.08,mp4a.40.2"),
                    ("360p-avc1/playlist.m3u8", 640, 360, "avc1.64001e,mp4a.40.2")
                ],
                encoding.Variants.Cast<HlsVideoVariant>().Select(v => (GetRelativePathHelper(v.EntryFile), v.Width, v.Height, v.Codecs)));
            //the initialization section of each stream is one of its files, before its segments, with its size
            Assert.Equal(
                FFmpegFmp4EncodingFiles[1..].Select(f => (f.Path, (long)Encoding.UTF8.GetByteCount(f.Content))),
                GetEncodingFilesHelper(encoding).Select(f => (GetRelativePathHelper(f), f.ByteSize)));
            //and it is counted in the size of its variant
            Assert.Equal(
                new[] { "720p/", "360p/", "360p-avc1/" }.Select(streamDirectory => FFmpegFmp4EncodingFiles
                    .Where(f => f.Path.StartsWith(streamDirectory, StringComparison.Ordinal))
                    .Sum(f => (long)Encoding.UTF8.GetByteCount(f.Content))),
                encoding.Variants.Select(v => v.TotalByteSize));
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ReadsAnFmp4EncodingOfFFmpegWithASharedAudioRendition()
        {
            // Setup.
            foreach (var (path, content) in FFmpegFmp4SharedAudioEncodingFiles[1..])
                await WriteFileHelper(path, content);

            // Action.
            var encoding = await ParseLocalMasterPlaylistHelper(FFmpegFmp4SharedAudioEncodingFiles[0].Content);

            // Assert.
            Assert.Equal(
                [("720p/playlist.m3u8", 1280, 720), ("360p/playlist.m3u8", 640, 360)],
                encoding.Variants.Select(v => (GetRelativePathHelper(v.EntryFile), v.Width, v.Height)));

            //the audio rendition has its playlist, its initialization section and its segments, after the files of
            //the variants, each with its size
            var audioRendition = Assert.Single(encoding.Renditions);
            Assert.Equal("audio/playlist.m3u8", GetRelativePathHelper(audioRendition.PlaylistFile));
            Assert.Equal(
                FFmpegFmp4SharedAudioEncodingFiles[1..].Select(f => (f.Path, (long)Encoding.UTF8.GetByteCount(f.Content))),
                GetEncodingFilesHelper(encoding).Select(f => (GetRelativePathHelper(f), f.ByteSize)));

            //and its size is counted in the one of the encoding, not in the ones of the variants
            Assert.Equal(
                FFmpegFmp4SharedAudioEncodingFiles
                    .Where(f => f.Path.StartsWith("audio/", StringComparison.Ordinal))
                    .Sum(f => (long)Encoding.UTF8.GetByteCount(f.Content)),
                audioRendition.TotalByteSize);
            Assert.Equal(
                FFmpegFmp4SharedAudioEncodingFiles.Sum(f => (long)Encoding.UTF8.GetByteCount(f.Content)),
                encoding.TotalByteSize);
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ReadsOnceAnAudioPlaylistOfSeveralGroups()
        {
            // Setup.
            foreach (var playlist in new[] { "audio", "720p", "360p" })
            {
                await WriteFileHelper($"{playlist}/playlist.m3u8", MediaPlaylistText);
                await WriteFileHelper($"{playlist}/segment0.ts", "segment0");
                await WriteFileHelper($"{playlist}/segment1.ts", "segment1");
            }

            // Action.
            //the same audio, in a group for the streams of each codec
            var encoding = await ParseLocalMasterPlaylistHelper(
                """
                #EXTM3U
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac-av1",NAME="audio",DEFAULT=YES,URI="audio/playlist.m3u8"
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac-avc1",NAME="audio",DEFAULT=YES,URI="audio/playlist.m3u8"
                #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720,CODECS="av01.0.05M.08,mp4a.40.2",AUDIO="aac-av1"
                720p/playlist.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=640x360,CODECS="avc1.64001e,mp4a.40.2",AUDIO="aac-avc1"
                360p/playlist.m3u8
                """);

            // Assert.
            //it is one rendition of the encoding, that every variant plays with, whose files are counted once
            var audioRendition = Assert.Single(encoding.Renditions);
            Assert.All(
                encoding.Variants.Cast<HlsVideoVariant>(),
                variant => Assert.Same(audioRendition, variant.AudioRendition));
            Assert.Equal(
                ["audio/playlist.m3u8", "audio/segment0.ts", "audio/segment1.ts"],
                audioRendition.MediaFiles.Prepend(audioRendition.PlaylistFile).Select(GetRelativePathHelper));
            Assert.Equal(
                encoding.MasterFile.ByteSize + encoding.Variants.Sum(v => v.TotalByteSize) + audioRendition.TotalByteSize,
                encoding.TotalByteSize);
        }

        [Theory]
        [InlineData( //of the same group
            """
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="audio",DEFAULT=YES,URI="en/playlist.m3u8"
            """,
            ",AUDIO=\"aac\"", "en",
            ",AUDIO=\"aac\"", "en")]
        [InlineData( //of two groups, declared in the other order
            """
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="low",NAME="audio",DEFAULT=YES,URI="en-low/playlist.m3u8"
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="high",NAME="audio",DEFAULT=YES,URI="en/playlist.m3u8"
            """,
            ",AUDIO=\"high\"", "en",
            ",AUDIO=\"low\"", "en-low")]
        [InlineData( //of no group
            """
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="audio",DEFAULT=YES,URI="en/playlist.m3u8"
            """,
            ",AUDIO=\"aac\"", "en",
            "", null)]
        [InlineData( //the default language of a group is not the first
            """
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="Français",LANGUAGE="fr",DEFAULT=NO,URI="fr/playlist.m3u8"
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="English",LANGUAGE="en",DEFAULT=YES,URI="en/playlist.m3u8"
            """,
            ",AUDIO=\"aac\"", "en",
            ",AUDIO=\"aac\"", "en")]
        [InlineData( //no language is the default
            """
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="Français",LANGUAGE="fr",URI="fr/playlist.m3u8"
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="English",LANGUAGE="en",URI="en/playlist.m3u8"
            """,
            ",AUDIO=\"aac\"", "fr",
            ",AUDIO=\"aac\"", "fr")]
        [InlineData( //the default language is inside the streams, and only the other has a playlist
            """
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="Français",LANGUAGE="fr",URI="fr/playlist.m3u8"
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="English",LANGUAGE="en",DEFAULT=YES
            """,
            ",AUDIO=\"aac\"", null,
            ",AUDIO=\"aac\"", null)]
        [InlineData( //a group of another type with the same name
            """
            #EXT-X-MEDIA:TYPE=CLOSED-CAPTIONS,GROUP-ID="aac",NAME="English",DEFAULT=YES,INSTREAM-ID="CC1"
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="audio",DEFAULT=YES,URI="en/playlist.m3u8"
            """,
            ",AUDIO=\"aac\"", "en",
            ",AUDIO=\"aac\"", "en")]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_GivesToEachVariantItsAudioRendition(
            string renditionTags,
            string audioAttribute720,
            string? expectedAudio720,
            string audioAttribute360,
            string? expectedAudio360)
        {
            // Setup.
            foreach (var playlist in new[] { "720p", "360p", "en", "en-low", "fr" })
            {
                await WriteFileHelper($"{playlist}/playlist.m3u8", MediaPlaylistText);
                await WriteFileHelper($"{playlist}/segment0.ts", "segment0");
                await WriteFileHelper($"{playlist}/segment1.ts", "segment1");
            }

            // Action.
            var encoding = await ParseLocalMasterPlaylistHelper(
                $"""
                 #EXTM3U
                 {renditionTags}
                 #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720{audioAttribute720}
                 720p/playlist.m3u8
                 #EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=640x360{audioAttribute360}
                 360p/playlist.m3u8
                 """);

            // Assert.
            var audioRenditions = encoding.Variants.Cast<HlsVideoVariant>().Select(v => v.AudioRendition).ToArray();
            Assert.Equal(
                [expectedAudio720, expectedAudio360],
                audioRenditions.Select(r => r is null ? null : Path.GetDirectoryName(GetRelativePathHelper(r.PlaylistFile))));

            //they are the ones of the encoding, which has every rendition with a playlist
            Assert.All(audioRenditions.OfType<HlsRendition>(), r => Assert.Contains(r, encoding.Renditions));
            Assert.Equal(
                renditionTags.Split("URI=").Length - 1,
                encoding.Renditions.Count);
        }

        [Theory, MemberData(nameof(ParseMasterPlaylistTests))]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ReadsTheStreams(
            ParseMasterPlaylistTestElement test)
        {
            ArgumentNullException.ThrowIfNull(test);

            // Setup.
            foreach (var (uri, _, _) in test.ExpectedStreams)
            {
                var streamDirectory = Path.GetDirectoryName(uri)!;
                await WriteFileHelper(uri, MediaPlaylistText);
                await WriteFileHelper(Path.Combine(streamDirectory, "segment0.ts"), "segment0");
                await WriteFileHelper(Path.Combine(streamDirectory, "segment1.ts"), "segment1");
            }

            // Action.
            var encoding = await ParseLocalMasterPlaylistHelper(test.MasterPlaylistText);

            // Assert.
            Assert.Equal(
                test.ExpectedStreams,
                encoding.Variants.Select(v => (GetRelativePathHelper(v.EntryFile), v.Width, v.Height)));
            Assert.Empty(encoding.Renditions);
        }

        [Theory]
        [InlineData("SUBTITLES", HlsRenditionType.Subtitles)]
        [InlineData("VIDEO", HlsRenditionType.Video)]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ReadsTheRenditionsOfAnyType(
            string renditionTypeText,
            HlsRenditionType expectedRenditionType)
        {
            // Setup.
            await WriteStreamHelper("alternative");
            await WriteStreamHelper("720p");

            // Action.
            //the first rendition, an audio one without uri, has its media in the variant stream
            var encoding = await ParseLocalMasterPlaylistHelper(
                $"""
                #EXTM3U
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="audio",NAME="English",DEFAULT=YES
                #EXT-X-MEDIA:TYPE={renditionTypeText},GROUP-ID="alternative",NAME="Italiano",LANGUAGE="it",URI="alternative/playlist.m3u8"
                #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720,AUDIO="audio"
                720p/playlist.m3u8
                """);

            // Assert.
            //the rendition is of the encoding with its files, and it is not the audio of the variant
            var rendition = Assert.Single(encoding.Renditions);
            Assert.Equal((expectedRenditionType, "Italiano", "it"), (rendition.Type, rendition.Name, rendition.Language));
            Assert.Equal(
                ["alternative/playlist.m3u8", "alternative/segment0.ts", "alternative/segment1.ts"],
                rendition.MediaFiles.Prepend(rendition.PlaylistFile).Select(GetRelativePathHelper));
            Assert.Null(Assert.Single(encoding.Variants.Cast<HlsVideoVariant>()).AudioRendition);
            Assert.Equal(
                ["720p/playlist.m3u8", "alternative/playlist.m3u8"],
                encoding.PlaylistFiles.Select(GetRelativePathHelper));
            Assert.Equal(
                ["720p/segment0.ts", "720p/segment1.ts", "alternative/segment0.ts", "alternative/segment1.ts"],
                encoding.MediaFiles.Select(GetRelativePathHelper));
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_GivesTheNameAndTheLanguageOfEachAudioRendition()
        {
            // Setup.
            foreach (var playlist in new[] { "720p", "en", "it" })
                await WriteStreamHelper(playlist);

            // Action.
            var encoding = await ParseLocalMasterPlaylistHelper(
                """
                #EXTM3U
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="English",LANGUAGE="en",DEFAULT=YES,URI="en/playlist.m3u8"
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="Italiano",LANGUAGE="it",URI="it/playlist.m3u8"
                #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720,AUDIO="aac"
                720p/playlist.m3u8
                """);

            // Assert.
            //the audio of each language is of the encoding, with what a client needs to offer it
            Assert.Equal(
                [
                    (HlsRenditionType.Audio, "English", "en", "en/playlist.m3u8"),
                    (HlsRenditionType.Audio, "Italiano", "it", "it/playlist.m3u8")
                ],
                encoding.Renditions.Select(r => (r.Type, r.Name!, r.Language!, GetRelativePathHelper(r.PlaylistFile))));
        }

        [Theory]
        [InlineData("segment0")] //not a playlist
        [InlineData(MasterPlaylistText)]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_RefusesAStreamThatIsNotAMediaPlaylist(
            string streamPlaylistText)
        {
            // Setup.
            await WriteFileHelper("720p/playlist.m3u8", streamPlaylistText);

            // Action.
            var exception = await Assert.ThrowsAsync<FormatException>(() => ParseLocalMasterPlaylistHelper(MasterPlaylistText));

            // Assert.
            Assert.Contains("playlist.m3u8", exception.Message, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData(",CODECS=\"mp4a.40.2\"", "mp4a.40.2")] //as FFmpeg writes it
        [InlineData("", null)] //told by its playlist alone
        [InlineData(",CODECS=\"avc1.42c01f\"", "avc1.42c01f")] //told by its playlist, whatever its codecs
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ReadsAStreamWithTheAudioOfARenditionAsAnAudioVariant(
            string codecsAttribute,
            string? expectedCodecs)
        {
            // Setup.
            //the output of FFmpeg 9.1 with the audio in a rendition, which it lists also as a variant stream
            await WriteStreamHelper("audio");
            await WriteStreamHelper("720p");

            // Action.
            var encoding = await ParseLocalMasterPlaylistHelper(
                $"""
                #EXTM3U
                #EXT-X-VERSION:3
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="group_aud",NAME="audio_0",DEFAULT=YES,CHANNELS="1",URI="audio/playlist.m3u8"
                #EXT-X-STREAM-INF:BANDWIDTH=77483,AVERAGE-BANDWIDTH=75503{codecsAttribute},AUDIO="group_aud"
                audio/playlist.m3u8

                #EXT-X-STREAM-INF:BANDWIDTH=7279299,AVERAGE-BANDWIDTH=7244553,RESOLUTION=1280x720,CODECS="avc1.42c01f,mp4a.40.2",AUDIO="group_aud"
                720p/playlist.m3u8

                """);

            // Assert.
            //the stream without resolution is not a variant of the video
            var variant = Assert.Single(encoding.Variants.Cast<HlsVideoVariant>());
            Assert.Equal(("720p/playlist.m3u8", 1280, 720), (GetRelativePathHelper(variant.EntryFile), variant.Width, variant.Height));

            //it has the playlist and the files of the rendition, which are of the encoding once
            var audioVariant = Assert.Single(encoding.AudioVariants);
            var audioRendition = Assert.Single(encoding.Renditions);
            Assert.Equal(expectedCodecs, audioVariant.Codecs);
            Assert.Same(audioRendition, variant.AudioRendition);
            Assert.Same(audioRendition.PlaylistFile, audioVariant.PlaylistFile);
            Assert.Equal(audioRendition.MediaFiles, audioVariant.MediaFiles);
            Assert.Equal(["720p/playlist.m3u8", "audio/playlist.m3u8"], encoding.PlaylistFiles.Select(GetRelativePathHelper));
            Assert.Equal(
                ["720p/segment0.ts", "720p/segment1.ts", "audio/segment0.ts", "audio/segment1.ts"],
                encoding.MediaFiles.Select(GetRelativePathHelper));
            Assert.Equal(GetDirectoryByteSizeHelper(), encoding.TotalByteSize);
        }

        [Theory]
        [InlineData("mp4a.40.2")]
        [InlineData("ac-3")]
        [InlineData("ec-3")]
        [InlineData("fLaC")]
        [InlineData("Opus")]
        [InlineData("mp4a.40.2,ec-3")]
        [InlineData("mp4a.40.2, ac-3")]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ReadsAStreamOfAudioCodecsAsAnAudioVariant(string codecs)
        {
            // Setup.
            await WriteStreamHelper("audio-only");
            await WriteStreamHelper("720p");

            // Action.
            //the stream is told by its codecs: what its reader knows of it is not looked for
            var encoding = await ParseLocalMasterPlaylistHelper(
                $"""
                #EXTM3U
                #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720
                720p/playlist.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=77483,CODECS="{codecs}"
                audio-only/playlist.m3u8
                """,
                new Dictionary<string, (int Width, int Height)?> { ["audio-only/playlist.m3u8"] = (640, 360) });

            // Assert.
            Assert.Equal(["720p/playlist.m3u8"], encoding.Variants.Select(v => GetRelativePathHelper(v.EntryFile)));
            var audioVariant = Assert.Single(encoding.AudioVariants);
            Assert.Equal(codecs, audioVariant.Codecs);
            Assert.Equal(
                ["audio-only/playlist.m3u8", "audio-only/segment0.ts", "audio-only/segment1.ts"],
                audioVariant.MediaFiles.Prepend(audioVariant.PlaylistFile).Select(GetRelativePathHelper));
            Assert.Empty(encoding.Renditions);
        }

        [Theory]
        [InlineData("")] //it declares nothing of its media
        [InlineData(",CODECS=\"avc1.64001e,mp4a.40.2\"")] //it declares a video codec
        [InlineData(",CODECS=\"mp4a.40.2,wvtt\"")] //it declares a codec that is not known as an audio one
        [InlineData(",CODECS=\"\"")]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_AsksItsReaderForAStreamThatDoesNotTellItsMedia(
            string streamAttributes)
        {
            // Setup.
            await WriteStreamHelper("360p");
            await WriteStreamHelper("720p");

            var masterPlaylistText =
                $"""
                #EXTM3U
                #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720
                720p/playlist.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=1000000{streamAttributes}
                360p/playlist.m3u8
                """;

            // Action.
            //the resolution of the first stream is the one that it declares, whatever its reader says
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                ParseLocalMasterPlaylistHelper(
                    masterPlaylistText,
                    new Dictionary<string, (int Width, int Height)?> { ["720p/playlist.m3u8"] = (1920, 1080) }));
            var videoEncoding = await ParseLocalMasterPlaylistHelper(
                masterPlaylistText,
                new Dictionary<string, (int Width, int Height)?>
                {
                    ["720p/playlist.m3u8"] = (1920, 1080),
                    ["360p/playlist.m3u8"] = (640, 360)
                });
            var audioEncoding = await ParseLocalMasterPlaylistHelper(
                masterPlaylistText,
                new Dictionary<string, (int Width, int Height)?> { ["360p/playlist.m3u8"] = null });

            // Assert.
            //without what its reader knows, the stream is refused by its number
            Assert.Contains("stream 2 ", exception.Message, StringComparison.Ordinal);

            //with a resolution it is a variant of the video
            Assert.Equal(
                [("720p/playlist.m3u8", 1280, 720), ("360p/playlist.m3u8", 640, 360)],
                videoEncoding.Variants.Select(v => (GetRelativePathHelper(v.EntryFile), v.Width, v.Height)));
            Assert.Empty(videoEncoding.AudioVariants);

            //without one it has the audio alone
            Assert.Equal(
                [("720p/playlist.m3u8", 1280, 720)],
                audioEncoding.Variants.Select(v => (GetRelativePathHelper(v.EntryFile), v.Width, v.Height)));
            Assert.Equal(
                "360p/playlist.m3u8",
                GetRelativePathHelper(Assert.Single(audioEncoding.AudioVariants).PlaylistFile));
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_AsksItsReaderForAStreamWithThePlaylistOfAVideoRendition()
        {
            // Setup.
            await WriteStreamHelper("main");
            await WriteStreamHelper("720p");

            // Action.
            //the stream is the default rendition of its video group, and declares no resolution: only an audio rendition
            //tells that the stream with its playlist has the audio alone
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => ParseLocalMasterPlaylistHelper(
                """
                #EXTM3U
                #EXT-X-MEDIA:TYPE=VIDEO,GROUP-ID="angles",NAME="Main",DEFAULT=YES,URI="main/playlist.m3u8"
                #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720
                720p/playlist.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=2149280,VIDEO="angles"
                main/playlist.m3u8
                """));

            // Assert.
            Assert.Contains("stream 2 ", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ReadsAnEncodingOfAudioAloneOfFFmpeg()
        {
            // Setup.
            foreach (var (path, content) in FFmpegAudioOnlyEncodingFiles[1..])
                await WriteFileHelper(path, content);

            // Action.
            var encoding = await ParseLocalMasterPlaylistHelper(FFmpegAudioOnlyEncodingFiles[0].Content);

            // Assert.
            //the encoding of a content with the audio alone has no video variant: its stream is a variant with the
            //audio alone, with the codecs that the master playlist declares
            Assert.Empty(encoding.Variants);
            Assert.True(encoding.IsAudioOnly);
            var audioVariant = Assert.Single(encoding.AudioVariants);
            Assert.Equal("mp4a.40.2", audioVariant.Codecs);

            //its media file is listed by its parts, the initialization section too, and is of the variant once
            Assert.Equal(
                ["audio/playlist.m3u8", "audio/playlist.m4s"],
                audioVariant.MediaFiles.Prepend(audioVariant.PlaylistFile).Select(GetRelativePathHelper));

            //its playlist is the one of the audio rendition too, and is of the encoding once
            Assert.Same(audioVariant.PlaylistFile, Assert.Single(encoding.Renditions).PlaylistFile);
            Assert.Equal(["audio/playlist.m3u8"], encoding.PlaylistFiles.Select(GetRelativePathHelper));
            Assert.Equal(["audio/playlist.m4s"], encoding.MediaFiles.Select(GetRelativePathHelper));
            Assert.Equal(
                FFmpegAudioOnlyEncodingFiles.Sum(f => (long)Encoding.UTF8.GetByteCount(f.Content)),
                encoding.TotalByteSize);

            //it lasts as its audio, to the millisecond
            Assert.Equal(TimeSpan.FromMilliseconds(12_005), encoding.Duration);
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ReadsTheIFramePlaylists()
        {
            // Setup.
            //the i-frame playlist lists the segments of its variant, by the part of each that holds a key frame
            await WriteStreamHelper("720p");
            await WriteFileHelper(
                "720p/iframes.m3u8",
                """
                #EXTM3U
                #EXT-X-VERSION:4
                #EXT-X-TARGETDURATION:10
                #EXT-X-I-FRAMES-ONLY
                #EXTINF:9.009,
                #EXT-X-BYTERANGE:4@0
                segment0.ts
                #EXTINF:3.003,
                #EXT-X-BYTERANGE:4@0
                segment1.ts
                #EXT-X-ENDLIST
                """);

            // Action.
            var encoding = await ParseLocalMasterPlaylistHelper(
                """
                #EXTM3U
                #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720
                720p/playlist.m3u8
                #EXT-X-I-FRAME-STREAM-INF:BANDWIDTH=86000,RESOLUTION=1280x720,URI="720p/iframes.m3u8"
                """);

            // Assert.
            //the i-frame stream is not a variant of the video
            var variant = Assert.Single(encoding.Variants.Cast<HlsVideoVariant>());
            Assert.Equal("720p/playlist.m3u8", GetRelativePathHelper(variant.EntryFile));

            //its playlist is of the encoding, with the files of the variant: each is read and counted once
            var iFramePlaylist = Assert.Single(encoding.IFramePlaylists);
            Assert.Equal("720p/iframes.m3u8", GetRelativePathHelper(iFramePlaylist.PlaylistFile));
            Assert.Equal(variant.MediaFiles.Count, iFramePlaylist.MediaFiles.Count);
            Assert.All(
                variant.MediaFiles.Zip(iFramePlaylist.MediaFiles),
                files => Assert.Same(files.First, files.Second));
            Assert.Equal(["720p/playlist.m3u8", "720p/iframes.m3u8"], encoding.PlaylistFiles.Select(GetRelativePathHelper));
            Assert.Equal(["720p/segment0.ts", "720p/segment1.ts"], encoding.MediaFiles.Select(GetRelativePathHelper));
            Assert.Equal(GetDirectoryByteSizeHelper(), encoding.TotalByteSize);
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ReadsOnceAPlaylistOfMoreStreams()
        {
            // Setup.
            foreach (var playlist in new[] { "720p", "aac", "ac3" })
                await WriteStreamHelper(playlist);

            // Action.
            //the same video, with the audio of each codec
            var encoding = await ParseLocalMasterPlaylistHelper(
                """
                #EXTM3U
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="audio",DEFAULT=YES,URI="aac/playlist.m3u8"
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="ac3",NAME="audio",DEFAULT=YES,URI="ac3/playlist.m3u8"
                #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720,CODECS="avc1.64001f,mp4a.40.2",AUDIO="aac"
                720p/playlist.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=2349280,RESOLUTION=1280x720,CODECS="avc1.64001f,ac-3",AUDIO="ac3"
                720p/playlist.m3u8
                """);

            // Assert.
            //it is a variant each time, as the master playlist declares it, with its codecs and its audio
            var variants = encoding.Variants.Cast<HlsVideoVariant>().ToArray();
            Assert.Equal(
                [("avc1.64001f,mp4a.40.2", "aac/playlist.m3u8"), ("avc1.64001f,ac-3", "ac3/playlist.m3u8")],
                variants.Select(v => (v.Codecs!, GetRelativePathHelper(v.AudioRendition!.PlaylistFile))));

            //the variants share the playlist and its files, which are of the encoding once
            Assert.Same(variants[0].EntryFile, variants[1].EntryFile);
            Assert.All(
                variants[0].MediaFiles.Zip(variants[1].MediaFiles),
                files => Assert.Same(files.First, files.Second));
            Assert.Equal(
                ["720p/playlist.m3u8", "aac/playlist.m3u8", "ac3/playlist.m3u8"],
                encoding.PlaylistFiles.Select(GetRelativePathHelper));
            Assert.Equal(6, encoding.MediaFiles.Count);
            Assert.Equal(GetDirectoryByteSizeHelper(), encoding.TotalByteSize);
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ReadsOnceAFileThatTwoPlaylistsListWithTwoUris()
        {
            // Setup.
            //the i-frame playlist is in a directory of its own, and lists the segments of the variant from there. The
            //master playlist lists it with a uri that goes through another directory
            await WriteStreamHelper("720p");
            await WriteFileHelper(
                "iframes/720p.m3u8",
                """
                #EXTM3U
                #EXT-X-VERSION:4
                #EXT-X-TARGETDURATION:10
                #EXT-X-I-FRAMES-ONLY
                #EXTINF:9.009,
                #EXT-X-BYTERANGE:4@0
                ../720p/segment0.ts
                #EXTINF:3.003,
                #EXT-X-BYTERANGE:4@0
                ../720p/./segment1.ts
                #EXT-X-ENDLIST
                """);

            // Action.
            var encoding = await ParseLocalMasterPlaylistHelper(
                """
                #EXTM3U
                #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720
                720p/playlist.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=2349280,RESOLUTION=1280x720
                iframes/../720p/playlist.m3u8
                #EXT-X-I-FRAME-STREAM-INF:BANDWIDTH=86000,URI="iframes/720p.m3u8"
                """);

            // Assert.
            var variants = encoding.Variants.Cast<HlsVideoVariant>().ToArray();
            Assert.Same(variants[0].EntryFile, variants[1].EntryFile);
            Assert.All(
                variants[0].MediaFiles.Zip(Assert.Single(encoding.IFramePlaylists).MediaFiles),
                files => Assert.Same(files.First, files.Second));
            Assert.Equal(["720p/playlist.m3u8", "iframes/720p.m3u8"], encoding.PlaylistFiles.Select(GetRelativePathHelper));
            Assert.Equal(["720p/segment0.ts", "720p/segment1.ts"], encoding.MediaFiles.Select(GetRelativePathHelper));
            Assert.Equal(GetDirectoryByteSizeHelper(), encoding.TotalByteSize);
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ReadsOnceAnOnlineFileThatTwoPlaylistsListWithTwoUris()
        {
            // Setup.
            var onlineUFileProvider = new UFileProvider(BuildHttpClientFactoryHelper(new Dictionary<string, string>
            {
                ["https://example.com/videos/master.m3u8"] =
                    """
                    #EXTM3U
                    #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720
                    720p/playlist.m3u8
                    #EXT-X-I-FRAME-STREAM-INF:BANDWIDTH=86000,URI="iframes/720p.m3u8"
                    """,
                ["https://example.com/videos/720p/playlist.m3u8"] = MediaPlaylistText,
                ["https://example.com/videos/720p/segment0.ts"] = "segment0",
                ["https://example.com/videos/720p/segment1.ts"] = "segment1",
                ["https://example.com/videos/iframes/720p.m3u8"] =
                    """
                    #EXTM3U
                    #EXT-X-TARGETDURATION:10
                    #EXT-X-I-FRAMES-ONLY
                    #EXTINF:9.009,
                    #EXT-X-BYTERANGE:4@0
                    ../720p/segment0.ts
                    #EXTINF:3.003,
                    #EXT-X-BYTERANGE:4@0
                    https://EXAMPLE.com/videos/720p/segment1.ts
                    #EXT-X-ENDLIST
                    """
            }));
            var hlsService = new HlsService(onlineUFileProvider);
            var masterFile = await FileBase.BuildFromUFileAsync(
                onlineUFileProvider.BuildNewUFile(new BasicUUri("https://example.com/videos/master.m3u8")),
                TestContext.Current.CancellationToken);
            var masterPlaylist = await hlsService.TryParseHlsMasterPlaylistFromFileAsync(
                masterFile,
                TestContext.Current.CancellationToken);
            Assert.NotNull(masterPlaylist);

            // Action.
            var encoding = await hlsService.ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
                masterFile,
                null,
                masterPlaylist,
                NoStreamResolutions,
                new MemoryChunkStore(),
                TestContext.Current.CancellationToken);

            // Assert.
            //the files of the i-frame playlist are the ones of the variant, with the uris that the variant lists
            Assert.All(
                Assert.Single(encoding.Variants.Cast<HlsVideoVariant>()).MediaFiles
                    .Zip(Assert.Single(encoding.IFramePlaylists).MediaFiles),
                files => Assert.Same(files.First, files.Second));
            Assert.Equal(
                [
                    new BasicUUri("https://example.com/videos/720p/segment0.ts", UUriKind.OnlineAbsolute),
                    new BasicUUri("https://example.com/videos/720p/segment1.ts", UUriKind.OnlineAbsolute)
                ],
                encoding.MediaFiles.Select(f => f.UUri));
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ReadsEveryPlaylistOfAMasterPlaylist()
        {
            // Setup.
            foreach (var playlist in new[] { "720p", "360p", "low", "en", "it", "subs" })
                await WriteStreamHelper(playlist);
            await WriteFileHelper(
                "720p/iframes.m3u8",
                "#EXTM3U\n#EXT-X-TARGETDURATION:10\n#EXT-X-I-FRAMES-ONLY\n#EXTINF:9.009,\n#EXT-X-BYTERANGE:4@0\nsegment0.ts\n#EXT-X-ENDLIST\n");

            // Action.
            //the audio of two languages, the subtitles, a video stream with its resolution and one without, two streams
            //with the audio alone, one of which is the audio of the first language, and an i-frame stream
            var encoding = await ParseLocalMasterPlaylistHelper(
                """
                #EXTM3U
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="English",LANGUAGE="en",DEFAULT=YES,URI="en/playlist.m3u8"
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="Italiano",LANGUAGE="it",URI="it/playlist.m3u8"
                #EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID="subs",NAME="English",LANGUAGE="en",URI="subs/playlist.m3u8"
                #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720,CODECS="avc1.64001f,mp4a.40.2",AUDIO="aac",SUBTITLES="subs"
                720p/playlist.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=1000000,AUDIO="aac",SUBTITLES="subs"
                360p/playlist.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=77483,CODECS="mp4a.40.2",AUDIO="aac"
                en/playlist.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=32000,CODECS="mp4a.40.5"
                low/playlist.m3u8
                #EXT-X-I-FRAME-STREAM-INF:BANDWIDTH=86000,RESOLUTION=1280x720,URI="720p/iframes.m3u8"
                """,
                new Dictionary<string, (int Width, int Height)?> { ["360p/playlist.m3u8"] = (640, 360) });

            // Assert.
            Assert.Equal(
                [("720p/playlist.m3u8", 1280, 720), ("360p/playlist.m3u8", 640, 360)],
                encoding.Variants.Select(v => (GetRelativePathHelper(v.EntryFile), v.Width, v.Height)));
            Assert.Equal(
                [("en/playlist.m3u8", "mp4a.40.2"), ("low/playlist.m3u8", "mp4a.40.5")],
                encoding.AudioVariants.Select(v => (GetRelativePathHelper(v.PlaylistFile), v.Codecs!)));
            Assert.Equal(
                [
                    (HlsRenditionType.Audio, "en/playlist.m3u8"),
                    (HlsRenditionType.Audio, "it/playlist.m3u8"),
                    (HlsRenditionType.Subtitles, "subs/playlist.m3u8")
                ],
                encoding.Renditions.Select(r => (r.Type, GetRelativePathHelper(r.PlaylistFile))));
            Assert.Equal(
                ["720p/iframes.m3u8"],
                encoding.IFramePlaylists.Select(p => GetRelativePathHelper(p.PlaylistFile)));

            //each file of the directory is of the encoding once
            Assert.Equal(
                Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
                    .Select(path => Path.GetRelativePath(directory, path).Replace(Path.DirectorySeparatorChar, '/'))
                    .Where(path => path != "master.m3u8")
                    .Order(StringComparer.Ordinal),
                encoding.PlaylistFiles.Concat(encoding.MediaFiles).Select(GetRelativePathHelper).Order(StringComparer.Ordinal));
            Assert.Equal(GetDirectoryByteSizeHelper(), encoding.TotalByteSize);
        }

        [Theory]
        [InlineData("https://cdn.example.com/360p/playlist.m3u8", "scheme https")]
        [InlineData("/360p/playlist.m3u8", "rooted uri")]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_RefusesAUriOutOfTheManifestOfASwarmPlaylist(
            string streamUri,
            string expectedMessagePart)
        {
            // Setup.
            var chunkStore = new MemoryChunkStore();
            var rootReference = await UploadManifestHelper(
                chunkStore,
                [("videos/master.m3u8", SwarmReference.FromString(1.ToString("x64", CultureInfo.InvariantCulture)))]);
            var swarmUFileProvider = new UFileProvider(new Mock<IHttpClientFactory>().Object)
                .UseSwarmUFiles(BuildSwarmClientHelper(chunkStore, new Dictionary<SwarmAddress, string>
                {
                    [new SwarmAddress(rootReference, "videos/master.m3u8")] =
                        $"""
                        #EXTM3U
                        #EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=640x360
                        {streamUri}
                        """
                }));
            var hlsService = new HlsService(swarmUFileProvider);
            var masterAddress = new SwarmAddress(rootReference, "videos/master.m3u8");
            var masterFile = await FileBase.BuildFromUFileAsync(
                swarmUFileProvider.BuildNewUFile(new SwarmUUri(masterAddress)),
                TestContext.Current.CancellationToken);
            var masterPlaylist = await hlsService.TryParseHlsMasterPlaylistFromFileAsync(
                masterFile,
                TestContext.Current.CancellationToken);
            Assert.NotNull(masterPlaylist);

            // Action.
            //a player reading the playlist from a gateway would read the stream out of the manifest, where it is not
            //on Swarm: on another host, or at the root of the one of the gateway
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                hlsService.ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
                    masterFile,
                    masterAddress,
                    masterPlaylist,
                    NoStreamResolutions,
                    chunkStore,
                    TestContext.Current.CancellationToken));

            // Assert.
            Assert.Contains(expectedMessagePart, exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ResolvesAUriStartingWithAReferenceInTheManifestOfASwarmPlaylist()
        {
            // Setup.
            //another manifest, with the files of an encoding at its root
            var chunkStore = new MemoryChunkStore();
            var otherManifestFiles = new[] { "720p/playlist.m3u8", "audio/playlist.m3u8", "init.mp4", "0.m4s" }
                .Select((path, i) => (
                    Path: path,
                    Reference: SwarmReference.FromString((i + 101).ToString("x64", CultureInfo.InvariantCulture))))
                .ToArray();
            var otherReference = await UploadManifestHelper(chunkStore, otherManifestFiles);

            //the playlists name each file by the reference of the other manifest, as its first segment
            var masterPlaylistText =
                $"""
                #EXTM3U
                #EXT-X-VERSION:7
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",NAME="audio",DEFAULT=YES,URI="{otherReference}/audio/playlist.m3u8"
                #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720,AUDIO="aac"
                {otherReference}/720p/playlist.m3u8
                """;
            var mediaPlaylistText =
                $"""
                #EXTM3U
                #EXT-X-VERSION:7
                #EXT-X-TARGETDURATION:10
                #EXT-X-MAP:URI="{otherReference}/init.mp4"
                #EXTINF:9.009,
                {otherReference}/0.m4s
                #EXT-X-ENDLIST
                """;

            //the manifest of the master playlist, with the files where a player reading it from a gateway looks for
            //them: in the directory of the playlist listing them, in this manifest
            var swarmFiles = new (string Path, string Content)[]
                {
                    ("videos/master.m3u8", masterPlaylistText),
                    ($"videos/{otherReference}/720p/playlist.m3u8", mediaPlaylistText),
                    ($"videos/{otherReference}/720p/{otherReference}/init.mp4", "initialization section of 720p"),
                    ($"videos/{otherReference}/720p/{otherReference}/0.m4s", "segment 0 of 720p"),
                    ($"videos/{otherReference}/audio/playlist.m3u8", mediaPlaylistText),
                    ($"videos/{otherReference}/audio/{otherReference}/init.mp4", "initialization section of audio"),
                    ($"videos/{otherReference}/audio/{otherReference}/0.m4s", "segment 0 of audio")
                }
                .Select((f, i) => (
                    f.Path,
                    f.Content,
                    Reference: SwarmReference.FromString((i + 1).ToString("x64", CultureInfo.InvariantCulture))))
                .ToArray();
            var rootReference = await UploadManifestHelper(chunkStore, swarmFiles.Select(f => (f.Path, f.Reference)));

            var swarmUFileProvider = new UFileProvider(new Mock<IHttpClientFactory>().Object)
                .UseSwarmUFiles(BuildSwarmClientHelper(
                    chunkStore,
                    swarmFiles.Select(f => (Address: new SwarmAddress(rootReference, f.Path), f.Content))
                        .Concat(otherManifestFiles.Select(f => (
                            Address: new SwarmAddress(otherReference, f.Path),
                            Content: f.Path.EndsWith(".m3u8", StringComparison.Ordinal) ? mediaPlaylistText : "media")))
                        .ToDictionary(f => f.Address, f => f.Content)));
            var hlsService = new HlsService(swarmUFileProvider);
            var masterAddress = new SwarmAddress(rootReference, "videos/master.m3u8");
            var masterFile = await FileBase.BuildFromUFileAsync(
                swarmUFileProvider.BuildNewUFile(new SwarmUUri(masterAddress)),
                TestContext.Current.CancellationToken);
            var masterPlaylist = await hlsService.TryParseHlsMasterPlaylistFromFileAsync(
                masterFile,
                TestContext.Current.CancellationToken);
            Assert.NotNull(masterPlaylist);

            // Action.
            var encoding = await hlsService.ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
                masterFile,
                masterAddress,
                masterPlaylist,
                NoStreamResolutions,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            //every file is the one of this manifest, with its reference and its size
            Assert.Equal(
                swarmFiles[1..].Select(f => (
                    (UUri)new SwarmUUri($"{rootReference}/{f.Path}", UUriKind.OnlineAbsolute),
                    (SwarmReference?)f.Reference,
                    (long)Encoding.UTF8.GetByteCount(f.Content))),
                GetEncodingFilesHelper(encoding).Select(f => (f.UUri, f.SwarmReference, f.ByteSize)));
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ResolvesTheUrisOfAnOnlineMasterPlaylist()
        {
            // Setup.
            const string masterPlaylistText =
                """
                #EXTM3U
                #EXT-X-VERSION:3
                #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720
                720p/playlist.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=640x360
                https://cdn.example.com/360p/playlist.m3u8
                """;
            const string cdnStreamPlaylistText =
                """
                #EXTM3U
                #EXT-X-VERSION:7
                #EXT-X-TARGETDURATION:10
                #EXT-X-MAP:URI="https://cdn.example.com/init/360p.mp4"
                #EXTINF:9.009,
                segment0.m4s
                #EXT-X-ENDLIST
                """;
            var onlineUFileProvider = new UFileProvider(BuildHttpClientFactoryHelper(new Dictionary<string, string>
            {
                ["https://example.com/videos/master.m3u8"] = masterPlaylistText,
                ["https://example.com/videos/720p/playlist.m3u8"] = MediaPlaylistText,
                ["https://example.com/videos/720p/segment0.ts"] = "segment0",
                ["https://example.com/videos/720p/segment1.ts"] = "segment1",
                ["https://cdn.example.com/360p/playlist.m3u8"] = cdnStreamPlaylistText,
                ["https://cdn.example.com/init/360p.mp4"] = "init",
                ["https://cdn.example.com/360p/segment0.m4s"] = "segment0"
            }));
            var hlsService = new HlsService(onlineUFileProvider);
            var masterFile = await FileBase.BuildFromUFileAsync(
                onlineUFileProvider.BuildNewUFile(new BasicUUri("https://example.com/videos/master.m3u8")),
                TestContext.Current.CancellationToken);
            var masterPlaylist = await hlsService.TryParseHlsMasterPlaylistFromFileAsync(
                masterFile,
                TestContext.Current.CancellationToken);
            Assert.NotNull(masterPlaylist);

            // Action.
            var encoding = await hlsService.ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
                masterFile,
                null,
                masterPlaylist,
                NoStreamResolutions,
                new MemoryChunkStore(),
                TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal("https://example.com/videos/", encoding.EncodingDirectoryPath);
            Assert.Equal(
                [
                    new BasicUUri("https://example.com/videos/720p/playlist.m3u8", UUriKind.OnlineAbsolute),
                    new BasicUUri("https://example.com/videos/720p/segment0.ts", UUriKind.OnlineAbsolute),
                    new BasicUUri("https://example.com/videos/720p/segment1.ts", UUriKind.OnlineAbsolute),
                    new BasicUUri("https://cdn.example.com/360p/playlist.m3u8", UUriKind.OnlineAbsolute),
                    new BasicUUri("https://cdn.example.com/init/360p.mp4", UUriKind.OnlineAbsolute),
                    new BasicUUri("https://cdn.example.com/360p/segment0.m4s", UUriKind.OnlineAbsolute)
                ],
                GetEncodingFilesHelper(encoding).Select(f => f.UUri));
        }

        [Fact]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ReadsEachNodeOfASwarmManifestOnce()
        {
            // Setup.
            var (swarmClient, masterFile, masterAddress, segmentNames) = await SetupSwarmVideoHelper(50, "master.m3u8");
            var hlsService = new HlsService(BuildSwarmUFileProviderHelper(swarmClient));
            var masterPlaylist = await hlsService.TryParseHlsMasterPlaylistFromFileAsync(
                masterFile,
                TestContext.Current.CancellationToken);

            // Action.
            var encoding = await hlsService.ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
                masterFile,
                masterAddress,
                masterPlaylist!,
                NoStreamResolutions,
                new SwarmClientChunkStore(swarmClient),
                TestContext.Current.CancellationToken);

            // Assert.
            //its streams are in the same manifest
            Assert.Equal((segmentNames.Length + 1) * 2, GetEncodingFilesHelper(encoding).Count());
            var requestedChunks = Mock.Get(swarmClient).Invocations
                .Where(i => i.Method.Name == nameof(ISwarmClient.GetChunkAsync))
                .Select(i => (SwarmHash)i.Arguments[0]!)
                .ToArray();
            Assert.NotEmpty(requestedChunks);
            Assert.Equal(requestedChunks.Distinct().Count(), requestedChunks.Length);
        }

        [Theory]
        [InlineData("fmp4")]
        [InlineData("fmp4-shared-audio")]
        [InlineData("mpegts")]
        public async Task ParseVideoEncodingFromHlsMasterPlaylistFileAsync_ResolvesTheUrisReferencesAndSizesOfASwarmMasterPlaylist(
            string encodingFormat)
        {
            // Setup.
            //the files of an MPEG-TS or a fragmented MP4 encoding, this one also with its audio in a rendition, in the
            //directory "videos", each with a reference of its own
            var chunkStore = new MemoryChunkStore();
            (string Path, string Content)[] encodingFiles = encodingFormat switch
            {
                "fmp4" => FFmpegFmp4EncodingFiles,
                "fmp4-shared-audio" => FFmpegFmp4SharedAudioEncodingFiles,
                "mpegts" =>
                [
                    ("master.m3u8", MasterPlaylistText),
                    ("720p/playlist.m3u8", MediaPlaylistText),
                    ("720p/segment0.ts", "segment0"),
                    ("720p/segment1.ts", "segment1"),
                    ("360p/playlist.m3u8", MediaPlaylistText),
                    ("360p/segment0.ts", "segment0"),
                    ("360p/segment1.ts", "segment1")
                ],
                _ => throw new ArgumentOutOfRangeException(nameof(encodingFormat))
            };
            var swarmFiles = encodingFiles
                .Select((f, i) => (
                    Path: $"videos/{f.Path}",
                    f.Content,
                    Reference: SwarmReference.FromString((i + 1).ToString("x64", CultureInfo.InvariantCulture))))
                .ToArray();
            var rootReference = await UploadManifestHelper(chunkStore, swarmFiles.Select(f => (f.Path, f.Reference)));
            var swarmUFileProvider = new UFileProvider(new Mock<IHttpClientFactory>().Object)
                .UseSwarmUFiles(BuildSwarmClientHelper(
                    chunkStore,
                    swarmFiles.ToDictionary(f => new SwarmAddress(rootReference, f.Path), f => f.Content)));
            var hlsService = new HlsService(swarmUFileProvider);
            var masterAddress = new SwarmAddress(rootReference, "videos/master.m3u8");
            var masterFile = await FileBase.BuildFromUFileAsync(
                swarmUFileProvider.BuildNewUFile(new SwarmUUri(masterAddress)),
                TestContext.Current.CancellationToken);
            var masterPlaylist = await hlsService.TryParseHlsMasterPlaylistFromFileAsync(
                masterFile,
                TestContext.Current.CancellationToken);
            Assert.NotNull(masterPlaylist);

            // Action.
            var encoding = await hlsService.ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
                masterFile,
                masterAddress,
                masterPlaylist,
                NoStreamResolutions,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal($"{rootReference}/videos/", encoding.EncodingDirectoryPath);
            Assert.Equal(
                swarmFiles[1..].Select(f => (
                    (UUri)new SwarmUUri($"{rootReference}/{f.Path}", UUriKind.OnlineAbsolute),
                    (SwarmReference?)f.Reference,
                    (long)Encoding.UTF8.GetByteCount(f.Content))),
                GetEncodingFilesHelper(encoding).Select(f => (f.UUri, f.SwarmReference, f.ByteSize)));
        }

        [Theory, MemberData(nameof(ParseStreamPlaylistTests))]
        public async Task ParseVideoVariantFromHlsStreamPlaylistFileAsync_ReadsTheFiles(
            ParseStreamPlaylistTestElement test)
        {
            ArgumentNullException.ThrowIfNull(test);

            // Setup.
            var streamPlaylistFile = await BuildPlaylistFileHelper("playlist.m3u8", test.StreamPlaylistText);
            foreach (var file in test.ExpectedFiles)
                await WriteFileHelper(file, file);

            // Action.
            var variant = await new HlsService(uFileProvider).ParseVideoVariantFromHlsStreamPlaylistFileAsync(
                streamPlaylistFile,
                null,
                await ParseMediaPlaylistHelper(streamPlaylistFile),
                720,
                1280,
                null,
                null,
                new MemoryChunkStore(),
                TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal(test.ExpectedFiles, variant.MediaFiles.Select(GetRelativePathHelper));
        }

        [Theory]
        [InlineData("#EXTM3U\n#EXT-X-TARGETDURATION:10\n#EXT-X-ENDLIST")] //no file
        [InlineData("#EXTM3U\n#EXT-X-TARGETDURATION:10\n#EXT-X-MAP:URI=\"init.mp4\"\n#EXT-X-ENDLIST")] //only an initialization section
        public async Task ParseVideoVariantFromHlsStreamPlaylistFileAsync_RefusesAPlaylistWithoutSegments(
            string playlistText)
        {
            // Setup.
            var streamPlaylistFile = await BuildPlaylistFileHelper("playlist.m3u8", playlistText);
            var streamPlaylist = await ParseMediaPlaylistHelper(streamPlaylistFile);
            await WriteFileHelper("init.mp4", "init");

            // Action and assert.
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new HlsService(uFileProvider).ParseVideoVariantFromHlsStreamPlaylistFileAsync(
                    streamPlaylistFile,
                    null,
                    streamPlaylist,
                    720,
                    1280,
                    null,
                    null,
                    new MemoryChunkStore(),
                    TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task ParseVideoVariantFromHlsStreamPlaylistFileAsync_ReadsEachNodeOfASwarmManifestOnce()
        {
            // Setup.
            var (swarmClient, playlistFile, playlistAddress, segmentNames) = await SetupSwarmVideoHelper(100);
            var chunkStore = new SwarmClientChunkStore(swarmClient);

            // Action.
            var variant = await new HlsService(BuildSwarmUFileProviderHelper(swarmClient))
                .ParseVideoVariantFromHlsStreamPlaylistFileAsync(
                    playlistFile,
                    playlistAddress,
                    await ParseMediaPlaylistHelper(playlistFile),
                    720,
                    1280,
                    null,
                    null,
                    chunkStore,
                    TestContext.Current.CancellationToken);

            // Assert.
            //the files are in the order of the playlist, with one request for the size of each one
            Assert.Equal(segmentNames, variant.MediaFiles.Select(f => f.FileName));
            var requestedChunks = Mock.Get(swarmClient).Invocations
                .Where(i => i.Method.Name == nameof(ISwarmClient.GetChunkAsync))
                .Select(i => (SwarmHash)i.Arguments[0]!)
                .ToArray();
            Assert.InRange(requestedChunks.Length, segmentNames.Length, segmentNames.Length * 2);
            Assert.Equal(requestedChunks.Distinct().Count(), requestedChunks.Length);
            Assert.Equal(
                segmentNames.Length,
                Mock.Get(swarmClient).Invocations.Count(i => i.Method.Name == nameof(ISwarmClient.TryGetFileHeadersAsync)));
        }

        [Fact]
        public async Task ParseVideoVariantFromHlsStreamPlaylistFileAsync_ReadsMoreFilesAtATimeUpToALimit()
        {
            // Setup.
            //the node answers the sizes when as many as the limit are asked together, after a while in which no other one
            //has to come, and the last one first
            var (swarmClient, playlistFile, playlistAddress, segmentNames) = await SetupSwarmVideoHelper(
                HlsService.MaxConcurrentReads * 2);
            List<TaskCompletionSource> pendingRequests = [];
            var maxPendingRequests = 0;
            SetupFileHeadersHelper(swarmClient, async _ =>
            {
                var request = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                bool isLimitReached;
                lock (pendingRequests)
                {
                    pendingRequests.Add(request);
                    maxPendingRequests = Math.Max(maxPendingRequests, pendingRequests.Count);
                    isLimitReached = pendingRequests.Count == HlsService.MaxConcurrentReads;
                }
                if (isLimitReached)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(200));
                    TaskCompletionSource[] answeredRequests;
                    lock (pendingRequests)
                    {
                        answeredRequests = pendingRequests.AsEnumerable().Reverse().ToArray();
                        pendingRequests.Clear();
                    }
                    foreach (var answeredRequest in answeredRequests)
                        answeredRequest.SetResult();
                }
                await request.Task.WaitAsync(TimeSpan.FromSeconds(30)); //never answered by a reading with less files
                return 1;
            });

            // Action.
            var variant = await new HlsService(BuildSwarmUFileProviderHelper(swarmClient))
                .ParseVideoVariantFromHlsStreamPlaylistFileAsync(
                    playlistFile,
                    playlistAddress,
                    await ParseMediaPlaylistHelper(playlistFile),
                    720,
                    1280,
                    null,
                    null,
                    new SwarmClientChunkStore(swarmClient),
                    TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal(HlsService.MaxConcurrentReads, maxPendingRequests);
            Assert.Equal(segmentNames, variant.MediaFiles.Select(f => f.FileName));
        }

        [Fact]
        public async Task ParseVideoVariantFromHlsStreamPlaylistFileAsync_StopsAtTheFirstFileThatCanNotBeRead()
        {
            // Setup.
            var (swarmClient, playlistFile, playlistAddress, _) = await SetupSwarmVideoHelper(200);
            var playlist = await ParseMediaPlaylistHelper(playlistFile);
            var requests = 0;
            SetupFileHeadersHelper(swarmClient, _ =>
            {
                Interlocked.Increment(ref requests);
                throw new HttpRequestException("the node is down");
            });

            // Action.
            var exception = await Assert.ThrowsAsync<HttpRequestException>(
                () => new HlsService(BuildSwarmUFileProviderHelper(swarmClient))
                    .ParseVideoVariantFromHlsStreamPlaylistFileAsync(
                        playlistFile,
                        playlistAddress,
                        playlist,
                        720,
                        1280,
                        null,
                        null,
                        new SwarmClientChunkStore(swarmClient),
                        TestContext.Current.CancellationToken));

            // Assert.
            Assert.Equal("the node is down", exception.Message);
            Assert.InRange(requests, 1, HlsService.MaxConcurrentReads);
        }

        [Fact]
        public async Task ParseVideoVariantFromHlsStreamPlaylistFileAsync_StopsWhenCanceled()
        {
            // Setup.
            var streamPlaylistFile = await BuildPlaylistFileHelper(
                "playlist.m3u8",
                "#EXTM3U\n#EXT-X-TARGETDURATION:10\n#EXTINF:9.009,\n0.ts");
            var streamPlaylist = await ParseMediaPlaylistHelper(streamPlaylistFile);
            await WriteFileHelper("0.ts", "segment0");

            // Action and assert.
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                new HlsService(uFileProvider).ParseVideoVariantFromHlsStreamPlaylistFileAsync(
                    streamPlaylistFile,
                    null,
                    streamPlaylist,
                    720,
                    1280,
                    null,
                    null,
                    new MemoryChunkStore(),
                    new CancellationToken(true)));
        }

        [Fact]
        public async Task TryParseHlsMasterPlaylistFromFileAsync_ParsesAMasterPlaylist()
        {
            // Setup.
            var hlsService = new HlsService(uFileProvider);
            //the audio group of the first stream is declared after it
            var playlistFile = await BuildPlaylistFileHelper(
                "master.m3u8",
                """
                #EXTM3U
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="muxed",NAME="English",DEFAULT=YES
                #EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID="subs",NAME="English",LANGUAGE="en",URI="subs/en.m3u8"
                #EXT-X-MEDIA:TYPE=CLOSED-CAPTIONS,GROUP-ID="cc",NAME="English",INSTREAM-ID="CC1"
                #EXT-X-MEDIA:TYPE=VIDEO,GROUP-ID="angles",NAME="Wide",DEFAULT=NO,URI="wide/playlist.m3u8"
                #EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720,CODECS="av01.0.05M.08,mp4a.40.2",AUDIO="aac"
                720p/playlist.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=640x360,CODECS="mp4a.40.2",AUDIO="muxed"
                360p/playlist.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=77483,CODECS="mp4a.40.2"
                audio/playlist.m3u8
                #EXT-X-I-FRAME-STREAM-INF:BANDWIDTH=86000,RESOLUTION=1280x720,CODECS="av01.0.05M.08",URI="720p/iframes.m3u8"
                #EXT-X-I-FRAME-STREAM-INF:BANDWIDTH=40000,URI="360p/iframes.m3u8"
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",DEFAULT=YES,URI="audio/playlist.m3u8"
                """);

            // Action.
            var masterPlaylist = await hlsService.TryParseHlsMasterPlaylistFromFileAsync(
                playlistFile,
                TestContext.Current.CancellationToken);

            // Assert.
            //the codecs are a quoted string, whose commas separate the codecs and not the attributes. A stream that
            //declares its resolution has a video, also when it declares the codec of its audio alone
            Assert.NotNull(masterPlaylist);
            Assert.Equal<(string, int?, int?, string?, string?, bool)>(
                [
                    ("720p/playlist.m3u8", 1280, 720, "av01.0.05M.08,mp4a.40.2", "aac", false),
                    ("360p/playlist.m3u8", 640, 360, "mp4a.40.2", "muxed", false),
                    ("audio/playlist.m3u8", null, null, "mp4a.40.2", null, true)
                ],
                masterPlaylist.Streams.Select(s => (s.Uri, s.Width, s.Height, s.Codecs, s.AudioGroupId, s.IsAudioOnly)));
            Assert.Equal<(HlsRenditionType, string, string?, string?, bool, string?)>(
                [
                    (HlsRenditionType.Audio, "muxed", "English", null, true, null),
                    (HlsRenditionType.Subtitles, "subs", "English", "en", false, "subs/en.m3u8"),
                    (HlsRenditionType.ClosedCaptions, "cc", "English", null, false, null),
                    (HlsRenditionType.Video, "angles", "Wide", null, false, "wide/playlist.m3u8"),
                    (HlsRenditionType.Audio, "aac", null, null, true, "audio/playlist.m3u8") //a name is not asked for
                ],
                masterPlaylist.Renditions.Select(r => (r.Type, r.GroupId, r.Name, r.Language, r.IsDefault, r.Uri)));

            //an i-frame stream has its uri in its tag, and plays with no audio
            Assert.Equal<(string, int?, int?, string?, string?, bool)>(
                [
                    ("720p/iframes.m3u8", 1280, 720, "av01.0.05M.08", null, false),
                    ("360p/iframes.m3u8", null, null, null, null, false)
                ],
                masterPlaylist.IFrameStreams.Select(s => (s.Uri, s.Width, s.Height, s.Codecs, s.AudioGroupId, s.IsAudioOnly)));
        }

        [Theory]
        [InlineData("#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720", "line 2")] //a stream without uri, at the end
        [InlineData("#EXTM3U\n\n# a comment\n#EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720\n#EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=640x360\n360p/playlist.m3u8", "line 4")] //a stream without uri, before another
        [InlineData("#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280\n720p/playlist.m3u8", "line 2")] //a resolution without height
        [InlineData("#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720p\n720p/playlist.m3u8", "line 2")] //a resolution not numeric
        [InlineData("#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=2149280,CODECS=\"avc1.64001f,RESOLUTION=1280x720\n720p/playlist.m3u8", "line 2")] //an unterminated quoted string
        [InlineData("#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=2149280,CODECS=\"avc1.64001f,mp4a.40.2\"RESOLUTION=1280x720\n720p/playlist.m3u8", "line 2")] //a missing comma after a quoted string
        [InlineData("#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=2149280,AUTOSELECT,RESOLUTION=1280x720\n720p/playlist.m3u8", "line 2")] //an attribute without value
        [InlineData("#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720,AUTOSELECT\n720p/playlist.m3u8", "line 2")] //a last attribute without value
        [InlineData("#EXTM3U\n#EXT-X-MEDIA:GROUP-ID=\"aac\",NAME=\"audio\"\n#EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720\n720p/playlist.m3u8", "TYPE, at line 2")] //a rendition without type
        [InlineData("#EXTM3U\n#EXT-X-MEDIA:TYPE=TEXT,GROUP-ID=\"aac\",NAME=\"audio\"\n#EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720\n720p/playlist.m3u8", "TYPE, at line 2")] //a rendition of an unknown type
        [InlineData("#EXTM3U\n#EXT-X-MEDIA:TYPE=AUDIO,NAME=\"audio\"\n#EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720\n720p/playlist.m3u8", "GROUP-ID, at line 2")] //a rendition without group
        [InlineData("#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720,AUDIO=\"aac\"\n720p/playlist.m3u8", "audio group, at line 2")] //a stream of an audio group not declared
        [InlineData("#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720\n720p/playlist.m3u8\n#EXT-X-I-FRAME-STREAM-INF:BANDWIDTH=86000,RESOLUTION=1280x720", "URI, at line 4")] //an i-frame stream without uri
        [InlineData("#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720\n720p/playlist.m3u8\n#EXT-X-I-FRAME-STREAM-INF:BANDWIDTH=86000,RESOLUTION=1280,URI=\"720p/iframes.m3u8\"", "line 4")] //an i-frame stream with a resolution without height
        [InlineData("#EXTM3U\n#EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID=\"aac\",NAME=\"English\",URI=\"subs/en.m3u8\"\n#EXT-X-STREAM-INF:BANDWIDTH=2149280,RESOLUTION=1280x720,AUDIO=\"aac\"\n720p/playlist.m3u8", "audio group, at line 3")] //a stream of an audio group that is of another type
        public async Task TryParseHlsMasterPlaylistFromFileAsync_RefusesAMalformedPlaylist(
            string playlistText,
            string expectedMessagePart)
        {
            // Setup.
            var hlsService = new HlsService(uFileProvider);
            var playlistFile = await BuildPlaylistFileHelper("master.m3u8", playlistText);

            // Action.
            var exception = await Assert.ThrowsAsync<FormatException>(() =>
                hlsService.TryParseHlsMasterPlaylistFromFileAsync(playlistFile, TestContext.Current.CancellationToken));

            // Assert.
            Assert.Contains(expectedMessagePart, exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task TryParseHlsMasterPlaylistFromFileAsync_ReturnsNullForAMediaPlaylist()
        {
            // Setup.
            var hlsService = new HlsService(uFileProvider);
            var playlistFile = await BuildPlaylistFileHelper("playlist.m3u8", MediaPlaylistText);

            // Action.
            var masterPlaylist = await hlsService.TryParseHlsMasterPlaylistFromFileAsync(
                playlistFile,
                TestContext.Current.CancellationToken);

            // Assert.
            Assert.Null(masterPlaylist);
        }

        [Fact]
        public async Task TryParseHlsMediaPlaylistFromFileAsync_ParsesAMediaPlaylist()
        {
            // Setup.
            //an initialization section is of the segments that follow it, up to the next one
            var playlistFile = await BuildPlaylistFileHelper(
                "playlist.m3u8",
                """
                #EXTM3U
                #EXT-X-TARGETDURATION:9
                #EXTINF:2,a title, with a comma
                0.ts
                #EXT-X-MAP:URI="main/init.mp4"
                #EXTINF:8.333333,
                main/0.m4s
                #EXTINF:5.666667
                main/1.m4s
                #EXT-X-DISCONTINUITY
                #EXT-X-MAP:URI="ad/init.mp4"
                #EXTINF:3.003,
                ad/0.m4s
                """);

            // Action.
            var playlist = await new HlsService(uFileProvider).TryParseHlsMediaPlaylistFromFileAsync(
                playlistFile,
                TestContext.Current.CancellationToken);

            // Assert.
            Assert.NotNull(playlist);
            Assert.Equal<(string, TimeSpan, string?)>(
                [
                    ("0.ts", TimeSpan.FromSeconds(2), null),
                    ("main/0.m4s", TimeSpan.FromTicks(83_333_330), "main/init.mp4"),
                    ("main/1.m4s", TimeSpan.FromTicks(56_666_670), "main/init.mp4"),
                    ("ad/0.m4s", TimeSpan.FromTicks(30_030_000), "ad/init.mp4")
                ],
                playlist.Segments.Select(s => (s.Uri, s.Duration, s.InitializationSectionUri)));
            Assert.Equal(["0.ts", "main/init.mp4", "main/0.m4s", "main/1.m4s", "ad/init.mp4", "ad/0.m4s"], playlist.FileUris);
            Assert.Equal(TimeSpan.FromMilliseconds(19_003), playlist.Duration);
        }

        [Fact]
        public async Task TryParseHlsMediaPlaylistFromFileAsync_GivesTheDurationToTheMillisecond()
        {
            // Setup.
            //three segments of 8 seconds and a third, that the playlist declares as 24.999999 seconds
            var playlistFile = await BuildPlaylistFileHelper(
                "playlist.m3u8",
                "#EXTM3U\n#EXTINF:8.333333,\n0.ts\n#EXTINF:8.333333,\n1.ts\n#EXTINF:8.333333,\n2.ts\n");

            // Action.
            var playlist = await ParseMediaPlaylistHelper(playlistFile);

            // Assert.
            Assert.Equal(TimeSpan.FromSeconds(25), playlist.Duration);
        }

        [Theory]
        [InlineData("#EXT-X-ENDLIST", true)]
        [InlineData("#EXT-X-PLAYLIST-TYPE:VOD", false)]
        public async Task TryParseHlsMediaPlaylistFromFileAsync_TellsWhetherThePlaylistIsEnded(
            string tag,
            bool expectedResult)
        {
            // Action.
            //the tag can be anywhere
            var playlist = await ParseMediaPlaylistHelper(await BuildPlaylistFileHelper(
                "playlist.m3u8",
                $"#EXTM3U\n{tag}\n#EXTINF:9.009,\n0.ts\n"));

            // Assert.
            Assert.Equal(expectedResult, playlist.IsEnded);
        }

        [Theory]
        [InlineData("#EXTINF:9.009,\n0.ts", false)]
        [InlineData("#EXT-X-KEY:METHOD=NONE\n#EXTINF:9.009,\n0.ts", false)]
        [InlineData("#EXT-X-KEY:METHOD=AES-128,URI=\"0.key\"\n#EXTINF:9.009,\n0.ts", true)]
        [InlineData("#EXT-X-KEY:METHOD=SAMPLE-AES,URI=\"0.key\"\n#EXTINF:9.009,\n0.ts\n#EXT-X-KEY:METHOD=NONE\n#EXTINF:9.009,\n1.ts", true)] //only the first segment
        [InlineData("#EXT-X-KEY:METHOD=AES-128,URI=\"0.key\"\n#EXT-X-MAP:URI=\"init.mp4\"\n#EXT-X-KEY:METHOD=NONE\n#EXTINF:9.009,\n0.m4s", true)] //only the initialization section
        [InlineData("#EXTINF:9.009,\n0.ts\n#EXT-X-KEY:METHOD=AES-128,URI=\"0.key\"", false)] //no file after the key
        public async Task TryParseHlsMediaPlaylistFromFileAsync_TellsWhetherAFileIsEncrypted(
            string playlistLines,
            bool expectedResult)
        {
            // Action.
            var playlist = await ParseMediaPlaylistHelper(await BuildPlaylistFileHelper(
                "playlist.m3u8",
                $"#EXTM3U\n{playlistLines}\n#EXT-X-ENDLIST"));

            // Assert.
            Assert.Equal(expectedResult, playlist.IsEncrypted);
        }

        [Theory]
        [InlineData("#EXT-X-MAP:URI=\"init.mp4\"\n#EXTINF:9.009,\n0.m4s", false)]
        [InlineData("#EXT-X-MAP:URI=\"init.mp4\",BYTERANGE=\"720@0\"\n#EXTINF:9.009,\n0.m4s", true)]
        [InlineData("#EXT-X-MAP:URI=\"init.mp4\"\n#EXTINF:9.009,\n#EXT-X-BYTERANGE:1000@0\n0.m4s", true)]
        public async Task TryParseHlsMediaPlaylistFromFileAsync_TellsWhetherAFileIsListedByItsParts(
            string playlistLines,
            bool expectedResult)
        {
            // Action.
            var playlist = await ParseMediaPlaylistHelper(await BuildPlaylistFileHelper(
                "playlist.m3u8",
                $"#EXTM3U\n{playlistLines}\n#EXT-X-ENDLIST"));

            // Assert.
            Assert.Equal(expectedResult, playlist.HasByteRanges);
        }

        [Theory]
        [InlineData("#EXTM3U\n#EXT-X-TARGETDURATION:10\n0.ts", "line 3")] //a segment uri without duration
        [InlineData("#EXTM3U\n#EXT-X-TARGETDURATION:10\n#EXTINF:9.009,\n0.ts\n#EXTINF:3.003,", "line 5")] //a duration without uri
        [InlineData("#EXTM3U\n#EXTINF:,\n0.ts", "duration, at line 2")] //an empty duration
        [InlineData("#EXTM3U\n#EXTINF:-1,\n0.ts", "duration, at line 2")] //a negative duration
        [InlineData("#EXTM3U\n#EXTINF:9.009s,\n0.ts", "duration, at line 2")] //a duration not numeric
        [InlineData("#EXTM3U\n#EXTINF:900000000000,\n0.ts\n#EXTINF:900000000000,\n1.ts", "duration, at line 4")] //durations that overflow when summed
        [InlineData("#EXTM3U\n#EXT-X-KEY:URI=\"0.key\"\n#EXTINF:9.009,\n0.ts", "METHOD, at line 2")] //a key without method
        [InlineData("#EXTM3U\n\n# a comment\n#EXT-X-MAP:BYTERANGE=\"720@0\"\n#EXTINF:9.009,\n0.ts", "line 4")] //an initialization section without uri
        [InlineData("#EXTM3U\n#EXT-X-MAP:URI=\"init.mp4\",BYTERANGE=\"720@\"\n#EXTINF:9.009,\n0.ts", "byte range, at line 2")] //an initialization section with an empty offset
        [InlineData("#EXTM3U\n#EXT-X-MAP:URI=\"init.mp4\",BYTERANGE=\"720@0@720\"\n#EXTINF:9.009,\n0.ts", "byte range, at line 2")] //an initialization section with two offsets
        [InlineData("#EXTM3U\n#EXTINF:9.009,\n#EXT-X-BYTERANGE:+1000@0\n0.ts", "byte range, at line 3")] //a segment with a signed length
        [InlineData("#EXTM3U\n#EXTINF:9.009,\n#EXT-X-BYTERANGE:1000@0x10\n0.ts", "byte range, at line 3")] //a segment with an offset not decimal
        public async Task TryParseHlsMediaPlaylistFromFileAsync_RefusesAMalformedPlaylist(
            string playlistText,
            string expectedMessagePart)
        {
            // Setup.
            var playlistFile = await BuildPlaylistFileHelper("playlist.m3u8", playlistText);

            // Action.
            var exception = await Assert.ThrowsAsync<FormatException>(() =>
                new HlsService(uFileProvider).TryParseHlsMediaPlaylistFromFileAsync(
                    playlistFile,
                    TestContext.Current.CancellationToken));

            // Assert.
            Assert.Contains(expectedMessagePart, exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task TryParseHlsMediaPlaylistFromFileAsync_ReturnsNullForAMasterPlaylist()
        {
            // Setup.
            var playlistFile = await BuildPlaylistFileHelper("master.m3u8", MasterPlaylistText);

            // Action.
            var mediaPlaylist = await new HlsService(uFileProvider).TryParseHlsMediaPlaylistFromFileAsync(
                playlistFile,
                TestContext.Current.CancellationToken);

            // Assert.
            Assert.Null(mediaPlaylist);
        }

        [Theory]
        [InlineData("")]
        [InlineData("#EXT")]
        [InlineData("#EXTM3U8\n#EXTINF:9.009,\n0.ts")]
        [InlineData("#EXTINF:9.009,\n0.ts")]
        [InlineData("\n#EXTM3U\n#EXTINF:9.009,\n0.ts")] //the header is the first line
        public async Task TryParsePlaylistFromFileAsync_ReturnsNullForAFileThatIsNotAPlaylist(string text)
        {
            // Setup.
            var hlsService = new HlsService(uFileProvider);
            var file = await BuildPlaylistFileHelper("playlist.m3u8", text);

            // Action and assert.
            Assert.Null(await hlsService.TryParseHlsMasterPlaylistFromFileAsync(file, TestContext.Current.CancellationToken));
            Assert.Null(await hlsService.TryParseHlsMediaPlaylistFromFileAsync(file, TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task TryParsePlaylistFromFileAsync_ReadsOnlyTheStartOfAFileThatIsNotAPlaylist()
        {
            // Setup.
            //a video of 10 MB, whose bytes are downloaded as they are read
            List<CountedReadStream> streams = [];
            var file = new FileBase(
                10_000_000,
                "video.mp4",
                new StreamUFile(new BasicUUri("https://example.com/video.mp4"), () =>
                {
                    streams.Add(new CountedReadStream(new byte[10_000_000]));
                    return streams[^1];
                }),
                null);
            var hlsService = new HlsService(uFileProvider);

            // Action.
            var masterPlaylist = await hlsService.TryParseHlsMasterPlaylistFromFileAsync(file, TestContext.Current.CancellationToken);
            var mediaPlaylist = await hlsService.TryParseHlsMediaPlaylistFromFileAsync(file, TestContext.Current.CancellationToken);

            // Assert.
            Assert.Null(masterPlaylist);
            Assert.Null(mediaPlaylist);
            Assert.Equal(2, streams.Count);
            Assert.All(streams, stream => Assert.InRange(stream.ReadBytes, 1, 10_000));
            Assert.All(streams, stream => Assert.False(stream.CanRead)); //and the download is closed
        }

        // Helpers.
        private static async Task<SwarmResponseHeaders?> BuildFileHeadersHelper(Task<long> length) =>
            new(new Dictionary<string, IEnumerable<string>>
            {
                ["Content-Length"] = [(await length).ToString(CultureInfo.InvariantCulture)]
            });

        private static IHttpClientFactory BuildHttpClientFactoryHelper(IReadOnlyDictionary<string, string> files)
        {
            var httpClientFactoryMock = new Mock<IHttpClientFactory>();
            httpClientFactoryMock.Setup(f => f.CreateClient(It.IsAny<string>()))
                .Returns(() => new HttpClient(new StubHttpMessageHandler(files)));
            return httpClientFactoryMock.Object;
        }

        private async Task<FileBase> BuildPlaylistFileHelper(string path, string content) =>
            await FileBase.BuildFromUFileAsync(uFileProvider.BuildNewUFile(
                new BasicUUri(await WriteFileHelper(path, content), UUriKind.LocalAbsolute)));

        private static ISwarmClient BuildSwarmClientHelper(
            IReadOnlyChunkStore chunkStore,
            IReadOnlyDictionary<SwarmAddress, string> files)
        {
            byte[] GetContent(SwarmAddress address) => Encoding.UTF8.GetBytes(files[address]);
            SwarmResponseHeaders GetHeaders(SwarmAddress address) =>
                new(new Dictionary<string, IEnumerable<string>>
                {
                    ["Content-Length"] = [GetContent(address).Length.ToString(CultureInfo.InvariantCulture)]
                });

            var swarmClientMock = new Mock<ISwarmClient>();
            swarmClientMock.Setup(c => c.GetChunkAsync(
                    It.IsAny<SwarmHash>(),
                    It.IsAny<SwarmChunkBmt>(),
                    It.IsAny<bool?>(),
                    It.IsAny<long?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Returns(new InvocationFunc(invocation =>
                    chunkStore.GetAsync((SwarmHash)invocation.Arguments[0]!)));
            swarmClientMock.Setup(c => c.GetFileAsync(
                    It.IsAny<SwarmAddress>(),
                    It.IsAny<bool?>(),
                    It.IsAny<RedundancyLevel?>(),
                    It.IsAny<RedundancyStrategy?>(),
                    It.IsAny<bool?>(),
                    It.IsAny<string?>(),
                    It.IsAny<int?>(),
                    It.IsAny<long?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Returns(new InvocationFunc(invocation =>
                {
                    var address = (SwarmAddress)invocation.Arguments[0]!;
                    return Task.FromResult(new FileResponse(GetHeaders(address), new MemoryStream(GetContent(address))));
                }));
            swarmClientMock.Setup(c => c.TryGetFileHeadersAsync(
                    It.IsAny<SwarmAddress>(),
                    It.IsAny<long?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<RedundancyLevel?>(),
                    It.IsAny<RedundancyStrategy?>(),
                    It.IsAny<bool?>(),
                    It.IsAny<bool?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Returns(new InvocationFunc(invocation =>
                    Task.FromResult<SwarmResponseHeaders?>(GetHeaders((SwarmAddress)invocation.Arguments[0]!))));
            return swarmClientMock.Object;
        }

        //the files of the variants, each its playlist and then its media files, and then the ones of the renditions in
        //the same way
        //the bytes of the files that a test wrote, which are the ones of its encoding
        private long GetDirectoryByteSizeHelper() =>
            new DirectoryInfo(directory).GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);

        private static IEnumerable<FileBase> GetEncodingFilesHelper(HlsVideoEncoding encoding) =>
            encoding.Variants.Cast<HlsVideoVariant>().SelectMany(v => v.MediaFiles.Prepend(v.EntryFile))
                .Concat(encoding.Renditions.SelectMany(r => r.MediaFiles.Prepend(r.PlaylistFile)));

        private string GetRelativePathHelper(FileBase file) =>
            Path.GetRelativePath(directory, file.UUri.OriginalUri).Replace(Path.DirectorySeparatorChar, '/');

        private async Task<HlsMediaPlaylist> ParseMediaPlaylistHelper(FileBase playlistFile) =>
            await new HlsService(uFileProvider).TryParseHlsMediaPlaylistFromFileAsync(playlistFile) ??
            throw new InvalidOperationException("Not a media playlist");

        private async Task<HlsVideoEncoding> ParseLocalMasterPlaylistHelper(
            string masterPlaylistText,
            IReadOnlyDictionary<string, (int Width, int Height)?>? streamResolutions = null)
        {
            var hlsService = new HlsService(uFileProvider);
            var masterFile = await BuildPlaylistFileHelper("master.m3u8", masterPlaylistText);
            var masterPlaylist = await hlsService.TryParseHlsMasterPlaylistFromFileAsync(masterFile) ??
                throw new InvalidOperationException("Not a master playlist");

            return await hlsService.ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
                masterFile,
                null,
                masterPlaylist,
                streamResolutions ?? NoStreamResolutions,
                new MemoryChunkStore());
        }

        private static UFileProvider BuildSwarmUFileProviderHelper(ISwarmClient swarmClient) =>
            new UFileProvider(new Mock<IHttpClientFactory>().Object).UseSwarmUFiles(swarmClient);

        private static void SetupFileHeadersHelper(ISwarmClient swarmClient, Func<SwarmAddress, Task<long>> getLengthAsync) =>
            Mock.Get(swarmClient).Setup(c => c.TryGetFileHeadersAsync(
                    It.IsAny<SwarmAddress>(),
                    It.IsAny<long?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<RedundancyLevel?>(),
                    It.IsAny<RedundancyStrategy?>(),
                    It.IsAny<bool?>(),
                    It.IsAny<bool?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Returns(new InvocationFunc(invocation =>
                    BuildFileHeadersHelper(getLengthAsync((SwarmAddress)invocation.Arguments[0]!))));

        /// <summary>
        /// Put a video with two streams of some segments on Swarm, and forget the requests made to read its playlists
        /// </summary>
        private static async Task<(ISwarmClient SwarmClient, FileBase PlaylistFile, SwarmAddress PlaylistAddress, string[] SegmentNames)>
            SetupSwarmVideoHelper(int segmentsCount, string playlistPath = "720p/playlist.m3u8")
        {
            var segmentNames = Enumerable.Range(0, segmentsCount).Select(i => $"segment{i}.ts").ToArray();
            var chunkStore = new MemoryChunkStore();
            var files = new[] { "360p", "720p" }
                .SelectMany(stream => segmentNames.Select(name => (Path: $"{stream}/{name}", Content: name))
                    .Append((
                        Path: $"{stream}/playlist.m3u8",
                        Content: $"#EXTM3U\n{string.Concat(segmentNames.Select(name => $"#EXTINF:6,\n{name}\n"))}#EXT-X-ENDLIST\n")))
                .Append((Path: "master.m3u8", Content: MasterPlaylistText))
                .Select((f, i) => (
                    f.Path,
                    f.Content,
                    Reference: SwarmReference.FromString((i + 1).ToString("x64", CultureInfo.InvariantCulture))))
                .ToArray();
            var rootReference = await UploadManifestHelper(chunkStore, files.Select(f => (f.Path, f.Reference)));
            var swarmClient = BuildSwarmClientHelper(
                chunkStore,
                files.ToDictionary(f => new SwarmAddress(rootReference, f.Path), f => f.Content));
            var playlistAddress = new SwarmAddress(rootReference, playlistPath);
            var playlistFile = await BuildSwarmUFileProviderHelper(swarmClient).BuildSwarmFileAsync(playlistAddress);
            Mock.Get(swarmClient).Invocations.Clear();

            return (swarmClient, playlistFile, playlistAddress, segmentNames);
        }

        private static async Task<SwarmReference> UploadManifestHelper(
            IChunkStore chunkStore,
            IEnumerable<(string Path, SwarmReference Reference)> files)
        {
            var manifest = new WritableMantarayManifest(
                chunkStore,
                new FakePostageStamper(),
                RedundancyLevel.None,
                false,
                0,
                null);
            foreach (var (path, reference) in files)
                manifest.Add(path, ManifestEntry.NewFile(reference, new Dictionary<string, string>
                {
                    [ManifestEntry.FilenameKey] = path.Split(SwarmAddress.Separator)[^1]
                }));
            return await manifest.GetReferenceAsync(new Hasher());
        }

        /// <summary>
        /// Write a media playlist of two segments in a directory, with the segments
        /// </summary>
        private async Task WriteStreamHelper(string streamDirectory)
        {
            await WriteFileHelper($"{streamDirectory}/playlist.m3u8", MediaPlaylistText);
            await WriteFileHelper($"{streamDirectory}/segment0.ts", "segment0");
            await WriteFileHelper($"{streamDirectory}/segment1.ts", "segment1");
        }

        private async Task<string> WriteFileHelper(string path, string content)
        {
            var filePath = Path.Combine(directory, path);
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            await File.WriteAllTextAsync(filePath, content, TestContext.Current.CancellationToken);
            return filePath;
        }
    }
}
