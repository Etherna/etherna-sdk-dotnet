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
using Xunit;

namespace Etherna.Sdk.Tools.Video.Models
{
    public class VideoManifestVideoSourceAdditionalFileTest
    {
        // Tests.
        [Theory]
        [InlineData("720p/playlist.m3u8", "application/x-mpegURL")] //an Hls playlist
        [InlineData("720p/playlist.m3u", "application/x-mpegURL")]
        [InlineData("720p/0.ts", "video/MP2T")] //an MPEG-TS segment
        [InlineData("720p/init_0.mp4", "video/mp4")] //a fragmented MP4 initialization section
        [InlineData("720p/0.m4s", "video/iso.segment")] //a fragmented MP4 segment
        [InlineData("720p/0.m4v", "video/mp4")]
        [InlineData("720p/0.cmfv", "video/mp4")]
        [InlineData("audio/0.m4a", "audio/mp4")]
        [InlineData("audio/0.cmfa", "audio/mp4")]
        [InlineData("audio/0.aac", "audio/aac")] //the packed audio segments
        [InlineData("audio/0.ac3", "audio/ac3")]
        [InlineData("audio/0.ec3", "audio/eac3")]
        [InlineData("audio/0.mp3", "audio/mpeg")]
        [InlineData("subtitles/0.vtt", "text/vtt")] //a WebVTT segment
        [InlineData("subtitles/0.webvtt", "text/vtt")]
        [InlineData("720p/0.TS", "video/MP2T")] //whatever its case
        [InlineData("720p/0.mkv", "application/octet-stream")] //a format that Hls doesn't have
        [InlineData("720p/0", "application/octet-stream")] //no extension
        public void MimeContentType_IsTheOneOfTheFormatThatTheNameTells(string sourceRelativePath, string expectedMimeContentType)
        {
            // Setup.
            var additionalFile = new VideoManifestVideoSourceAdditionalFile(sourceRelativePath, SwarmReference.PlainZero, false);

            // Assert.
            Assert.Equal(expectedMimeContentType, additionalFile.MimeContentType);
        }

        [Theory]
        [InlineData("720p/playlist.m3u8")]
        [InlineData("720p/playlist")]
        [InlineData("720p/playlist.ts")]
        public void MimeContentType_IsTheOneOfAPlaylistWhateverItsName(string sourceRelativePath)
        {
            // Setup.
            var additionalFile = new VideoManifestVideoSourceAdditionalFile(sourceRelativePath, SwarmReference.PlainZero, true);

            // Assert.
            Assert.Equal("application/x-mpegURL", additionalFile.MimeContentType);
        }
    }
}
