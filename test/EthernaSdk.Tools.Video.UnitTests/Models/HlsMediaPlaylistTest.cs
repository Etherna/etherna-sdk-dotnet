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

using Etherna.Sdk.Tools.Video.Serialization;
using System;
using System.Collections.Generic;
using Xunit;

namespace Etherna.Sdk.Tools.Video.Models
{
    public class HlsMediaPlaylistTest
    {
        // Consts.
        //its files are each listed more than once, among tags that have an uri and are not of a file
        private const string PlaylistText =
            "#EXTM3U\r\n" +
            "#EXT-X-VERSION:7\r\n" +
            "\r\n" +
            "# a comment on 0.m4s\r\n" +
            "#EXT-X-KEY:METHOD=AES-128,URI=\"0.key\",IV=0x01\r\n" +
            "#EXT-X-MAP:BYTERANGE=\"720@0\",X-URI=\"other.mp4\",URI=\"init.mp4\"\r\n" +
            "#EXTINF:9.009,0.m4s\r\n" +
            "#EXT-X-BYTERANGE:1000@0\r\n" +
            "  0.m4s\t\r\n" +
            "#EXTINF:9.009,\r\n" +
            "#EXT-X-BYTERANGE:1000@1000\r\n" +
            "0.m4s\r\n" +
            "#EXT-X-MAP:URI=\"init.mp4\"\r\n" +
            "#EXTINF:3.003,\r\n" +
            "1.m4s";

        // Tests.
        [Fact]
        public void ToText_KeepsThePlaylistWithTheSameUris() =>
            Assert.Equal(PlaylistText, ParsePlaylistHelper(PlaylistText).ToText(uri => uri));

        [Theory]
        [InlineData("")]
        [InlineData("#0.m4s")] //it would be read as a tag, or as a comment
        [InlineData(" 0.m4s")]
        [InlineData("0\".m4s")]
        [InlineData("0\n.m4s")]
        public void ToText_RefusesAUriThatWouldBeReadAsAnother(string newUri)
        {
            // Setup.
            var playlist = ParsePlaylistHelper(PlaylistText);

            // Action and assert.
            Assert.Throws<ArgumentException>(() => playlist.ToText(_ => newUri));
        }

        [Fact]
        public void ToText_WritesTheNewUriOfEachFile()
        {
            // Setup.
            Dictionary<string, string> newUris = new()
            {
                ["0.m4s"] = "https://example.com/video-0.m4s?a=1,2",
                ["1.m4s"] = "1",
                ["init.mp4"] = "copy/init section.mp4"
            };

            // Action.
            var newText = ParsePlaylistHelper(PlaylistText).ToText(uri => newUris[uri]);

            // Assert.
            Assert.Equal(
                "#EXTM3U\r\n" +
                "#EXT-X-VERSION:7\r\n" +
                "\r\n" +
                "# a comment on 0.m4s\r\n" +
                "#EXT-X-KEY:METHOD=AES-128,URI=\"0.key\",IV=0x01\r\n" +
                "#EXT-X-MAP:BYTERANGE=\"720@0\",X-URI=\"other.mp4\",URI=\"copy/init section.mp4\"\r\n" +
                "#EXTINF:9.009,0.m4s\r\n" +
                "#EXT-X-BYTERANGE:1000@0\r\n" +
                "  https://example.com/video-0.m4s?a=1,2\t\r\n" +
                "#EXTINF:9.009,\r\n" +
                "#EXT-X-BYTERANGE:1000@1000\r\n" +
                "https://example.com/video-0.m4s?a=1,2\r\n" +
                "#EXT-X-MAP:URI=\"copy/init section.mp4\"\r\n" +
                "#EXTINF:3.003,\r\n" +
                "1",
                newText);
            Assert.Equal(newUris["init.mp4"], ParsePlaylistHelper(newText).FileUris[0]);
        }

        // Helpers.
        private static HlsMediaPlaylist ParsePlaylistHelper(string playlistText) =>
            HlsPlaylistParser.TryParseMediaPlaylist(playlistText, out var playlist) ?
                playlist :
                throw new InvalidOperationException("Not a media playlist");
    }
}
