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

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Etherna.Sdk.Tools.Video.Serialization.Dtos.PersonalData2
{
    /// <summary>
    /// Personal data of version 2, with compact keys. The client name and the client version are required, the
    /// values of the source are optional.
    /// </summary>
    [SuppressMessage("Performance", "CA1822:Mark members as static")]
    internal sealed class PersonalData2Dto
    {
        // Constructors.
        public PersonalData2Dto(
            string clientName,
            string clientVersion,
            string? sourceProviderName,
            string? sourceVideoId,
            string? sourceChannelId,
            string? sourcePlaylistId)
        {
            Cn = clientName;
            Cv = clientVersion;
            Sn = sourceProviderName;
            Sid = sourceVideoId;
            Ch = sourceChannelId;
            Pl = sourcePlaylistId;
        }
        public PersonalData2Dto() { }

        // Properties.
        public string V => "2";
        public string? Cn { get; set; }
        public string? Cv { get; set; }
        public string? Sn { get; set; }
        public string? Sid { get; set; }
        public string? Ch { get; set; }
        public string? Pl { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? ExtraElements { get; set; }
    }
}
