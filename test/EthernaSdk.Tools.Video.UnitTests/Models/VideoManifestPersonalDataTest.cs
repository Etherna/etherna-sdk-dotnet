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

using Xunit;

namespace Etherna.Sdk.Tools.Video.Models
{
    public class VideoManifestPersonalDataTest
    {
        // Tests.
        [Theory]
        [InlineData("MyClient", "0.1.2", "MySource", "myId", "myChannel", "myPlaylist", true)]
        [InlineData("OtherClient", "0.1.2", "MySource", "myId", "myChannel", "myPlaylist", false)]
        [InlineData("MyClient", "0.1.3", "MySource", "myId", "myChannel", "myPlaylist", false)]
        [InlineData("MyClient", "0.1.2", null, "myId", "myChannel", "myPlaylist", false)]
        [InlineData("MyClient", "0.1.2", "MySource", "otherId", "myChannel", "myPlaylist", false)]
        [InlineData("MyClient", "0.1.2", "MySource", "myId", null, "myPlaylist", false)]
        [InlineData("MyClient", "0.1.2", "MySource", "myId", "myChannel", null, false)]
        public void EqualsComparesEveryValue(
            string clientName,
            string clientVersion,
            string? sourceProviderName,
            string sourceVideoId,
            string? sourceChannelId,
            string? sourcePlaylistId,
            bool expectedResult)
        {
            // Setup.
            var personalData = new VideoManifestPersonalData(
                "MyClient", "0.1.2", "MySource", "myId", "myChannel", "myPlaylist");
            var other = new VideoManifestPersonalData(
                clientName, clientVersion, sourceProviderName, sourceVideoId, sourceChannelId, sourcePlaylistId);

            // Action.
            var result = personalData.Equals(other);

            // Assert.
            Assert.Equal(expectedResult, result);
        }

        [Theory]
        [InlineData(
            "EthernaImporter", "0.4.0.0", "youtube", "dQw4w9WgXcQ", "UCuAXFkgsw1L7xaCfnd5JJOw", "PLFgquLnL59alCl_2TQvOiD5Vgm1hCaGSI",
            """{"v":"2","cn":"EthernaImporter","cv":"0.4.0.0","sn":"youtube","sid":"dQw4w9WgXcQ","ch":"UCuAXFkgsw1L7xaCfnd5JJOw","pl":"PLFgquLnL59alCl_2TQvOiD5Vgm1hCaGSI"}""")]
        [InlineData(
            "EthernaImporter", "0.4.0.0", null, null, null, null,
            """{"v":"2","cn":"EthernaImporter","cv":"0.4.0.0"}""")]
        public void SerializeWritesVersion2(
            string clientName,
            string clientVersion,
            string? sourceProviderName,
            string? sourceVideoId,
            string? sourceChannelId,
            string? sourcePlaylistId,
            string expectedResult)
        {
            // Setup.
            var personalData = new VideoManifestPersonalData(
                clientName, clientVersion, sourceProviderName, sourceVideoId, sourceChannelId, sourcePlaylistId);

            // Action.
            var result = personalData.Serialize();

            // Assert.
            Assert.Equal(expectedResult, result);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("not json")]
        [InlineData("""["v","2"]""")]
        [InlineData("""{"cn":"MyClient","cv":"0.1.2","sid":"myId"}""")] //no version
        [InlineData("""{"v":2,"cn":"MyClient","cv":"0.1.2","sid":"myId"}""")] //version not a string
        [InlineData("""{"v":"3","cn":"MyClient","cv":"0.1.2","sid":"myId"}""")] //unknown version
        [InlineData("""{"v":"2","cliName":"MyClient","cliV":"0.1.2","srcName":"MySource","srcVId":"myId"}""")] //keys of version 1
        [InlineData("""{"v":"1","cn":"MyClient","cv":"0.1.2","sn":"MySource","sid":"myId"}""")] //keys of version 2
        [InlineData("""{"v":"1","cliV":"0.1.2","srcName":"MySource","srcVId":"myId"}""")]
        [InlineData("""{"v":"1","cliName":"MyClient","srcName":"MySource","srcVId":"myId"}""")]
        [InlineData("""{"v":"1","cliName":"MyClient","cliV":"0.1.2","srcVId":"myId"}""")]
        [InlineData("""{"v":"1","cliName":"MyClient","cliV":"0.1.2","srcName":"MySource"}""")]
        [InlineData("""{"v":"2","cv":"0.1.2","sid":"myId"}""")]
        [InlineData("""{"v":"2","cn":"MyClient","sid":"myId"}""")]
        [InlineData("""{"v":"2","cn":42,"cv":"0.1.2","sid":"myId"}""")]
        public void TryDeserializeRefusesWhatIsNotPersonalDataOfAKnownVersion(string? rawPersonalData)
        {
            // Action.
            var result = VideoManifestPersonalData.TryDeserialize(rawPersonalData, out var personalData);

            // Assert.
            Assert.False(result);
            Assert.Null(personalData);
        }

        [Fact]
        public void TryDeserializeVersion1()
        {
            // Setup.
            var rawPersonalData = """{"v":"1","cliName":"MyClient","cliV":"0.1.2","srcName":"MySource","srcVId":"myId"}""";

            // Action.
            var result = VideoManifestPersonalData.TryDeserialize(rawPersonalData, out var personalData);

            // Assert.
            Assert.True(result);
            Assert.NotNull(personalData);
            Assert.Equal("MyClient", personalData.ClientName);
            Assert.Equal("0.1.2", personalData.ClientVersion);
            Assert.Null(personalData.SourceChannelId);
            Assert.Null(personalData.SourcePlaylistId);
            Assert.Equal("MySource", personalData.SourceProviderName);
            Assert.Equal("myId", personalData.SourceVideoId);
        }

        [Theory]
        [InlineData(
            """{"v":"2","cn":"EthernaImporter","cv":"0.4.0.0","sn":"youtube","sid":"dQw4w9WgXcQ","ch":"UCuAXFkgsw1L7xaCfnd5JJOw","pl":"PLFgquLnL59alCl_2TQvOiD5Vgm1hCaGSI"}""",
            "EthernaImporter", "0.4.0.0", "youtube", "dQw4w9WgXcQ", "UCuAXFkgsw1L7xaCfnd5JJOw", "PLFgquLnL59alCl_2TQvOiD5Vgm1hCaGSI")]
        [InlineData(
            """{"v":"2","cn":"EthernaImporter","cv":"0.4.0.0","sid":"myId"}""",
            "EthernaImporter", "0.4.0.0", null, "myId", null, null)]
        [InlineData(
            """{"v":"2","cn":"EthernaImporter","cv":"0.4.0.0"}""",
            "EthernaImporter", "0.4.0.0", null, null, null, null)]
        [InlineData( //the version after other keys, and a key of a later release
            """{"cn":"EthernaImporter","cv":"0.4.0.0","v":"2","sid":"myId","x":"later"}""",
            "EthernaImporter", "0.4.0.0", null, "myId", null, null)]
        public void TryDeserializeVersion2(
            string rawPersonalData,
            string expectedClientName,
            string expectedClientVersion,
            string? expectedSourceProviderName,
            string? expectedSourceVideoId,
            string? expectedSourceChannelId,
            string? expectedSourcePlaylistId)
        {
            // Action.
            var result = VideoManifestPersonalData.TryDeserialize(rawPersonalData, out var personalData);

            // Assert.
            Assert.True(result);
            Assert.NotNull(personalData);
            Assert.Equal(expectedClientName, personalData.ClientName);
            Assert.Equal(expectedClientVersion, personalData.ClientVersion);
            Assert.Equal(expectedSourceChannelId, personalData.SourceChannelId);
            Assert.Equal(expectedSourcePlaylistId, personalData.SourcePlaylistId);
            Assert.Equal(expectedSourceProviderName, personalData.SourceProviderName);
            Assert.Equal(expectedSourceVideoId, personalData.SourceVideoId);
        }
    }
}
