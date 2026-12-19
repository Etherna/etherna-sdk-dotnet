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
using Xunit;

namespace Etherna.Sdk.Tools.UniversalFiles
{
    public class SwarmUUriTest
    {
        // Consts.
        private const string Reference = "0000000000000000000000000000000000000000000000000000000000000001";
        private const string OtherReference = "0000000000000000000000000000000000000000000000000000000000000002";

        // Classes.
        public class CombineTestElement(
            SwarmUUri[] uris,
            SwarmUUri expectedResult)
        {
            public SwarmUUri[] Uris { get; } = uris;
            public SwarmUUri ExpectedResult { get; } = expectedResult;
        }

        // Data.
        public static IEnumerable<object[]> CombineTests
        {
            get
            {
                var tests = new List<CombineTestElement>
                {
                    //relative to relative
                    new([new SwarmUUri("dir/"), new SwarmUUri("file.txt")],
                        new SwarmUUri("dir/file.txt", UUriKind.OnlineRelative)),

                    //relative file to relative, whose last segment is replaced
                    new([new SwarmUUri("dir"), new SwarmUUri("file.txt")],
                        new SwarmUUri("file.txt", UUriKind.OnlineRelative)),

                    //absolute to relative, a directory only with a trailing slash
                    new([new SwarmUUri($"{Reference}/dir"), new SwarmUUri("file.txt")],
                        new SwarmUUri($"{Reference}/file.txt", UUriKind.OnlineAbsolute)),

                    new([new SwarmUUri($"{Reference}/dir/"), new SwarmUUri("file.txt")],
                        new SwarmUUri($"{Reference}/dir/file.txt", UUriKind.OnlineAbsolute)),

                    //absolute to rooted relative, that keeps the reference
                    new([new SwarmUUri($"{Reference}/dir"), new SwarmUUri("/other/file.txt")],
                        new SwarmUUri($"{Reference}/other/file.txt", UUriKind.OnlineAbsolute)),

                    //the last absolute uri is kept, as it is
                    new([new SwarmUUri("dir"), new SwarmUUri($"{Reference}/a"), new SwarmUUri($"{OtherReference}/b/"), new SwarmUUri("file.txt")],
                        new SwarmUUri($"{OtherReference}/b/file.txt", UUriKind.OnlineAbsolute)),
                };

                return tests.Select(t => new object[] { t });
            }
        }

        // Tests.
        [Theory, MemberData(nameof(CombineTests))]
        public void Combine(CombineTestElement test)
        {
            var result = SwarmUUri.Combine(test.Uris);

            Assert.Equal(test.ExpectedResult, result);
        }

        [Fact]
        public void FromString_ReadsTheUriFromItsString()
        {
            // Setup.
            var address = new SwarmUUri($"{Reference}/dir/file.txt");
            var relativeUri = new SwarmUUri("dir/file.txt");

            // Assert.
            //an address has its scheme, that a relative uri hasn't
            Assert.Equal($"bzz://{Reference}/dir/file.txt", address.ToString());
            Assert.Equal(address, SwarmUUri.FromString(address.ToString()));
            Assert.Equal(address, SwarmUUri.FromString(address.OriginalUri));
            Assert.Equal("dir/file.txt", relativeUri.ToString());
            Assert.Equal(relativeUri, SwarmUUri.FromString(relativeUri.ToString()));
        }

        [Theory]
        [InlineData("bzz://")]
        [InlineData("bzz://file.txt")]
        public void FromString_RefusesTheSchemeWithoutAnAddress(string uri) =>
            Assert.ThrowsAny<ArgumentException>(() => SwarmUUri.FromString(uri));

        [Theory]
        [InlineData("file.txt", Reference, $"{Reference}/file.txt")]
        [InlineData("file.txt", $"{Reference}/dir", $"{Reference}/file.txt")] //a file, without a trailing slash
        [InlineData("file.txt", $"{Reference}/dir/", $"{Reference}/dir/file.txt")]
        [InlineData("/file.txt", $"{Reference}/dir/", $"{Reference}/file.txt")]
        public void ToAbsoluteUri(string uri, string baseDirectory, string expectedUri)
        {
            var result = new SwarmUUri(uri).ToAbsoluteUri(baseDirectory: baseDirectory);

            Assert.Equal(new SwarmUUri(expectedUri, UUriKind.OnlineAbsolute), result);
        }
    }
}
