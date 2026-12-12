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
using Etherna.Sdk.Tools.Video.Serialization.Dtos.PersonalData2;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Etherna.Sdk.Tools.Video.Models
{
    public class VideoManifestPersonalData(
        string clientName,
        string clientVersion,
        string? sourceProviderName,
        string? sourceVideoId,
        string? sourceChannelId,
        string? sourcePlaylistId)
    {
        // Properties.
        public string ClientName { get; } = clientName;
        public string ClientVersion { get; } = clientVersion;
        public string? SourceChannelId { get; } = sourceChannelId;
        public string? SourcePlaylistId { get; } = sourcePlaylistId;
        public string? SourceProviderName { get; } = sourceProviderName;
        public string? SourceVideoId { get; } = sourceVideoId;

        // Static methods.
        /// <summary>
        /// Read personal data of version 1 or 2, in the shape of the version their key "v" declares.
        /// </summary>
        /// <param name="rawPersonalData">The personal data as a JSON string.</param>
        /// <param name="personalData">The personal data read, or null.</param>
        /// <returns>
        /// False when the string is not a JSON object, declares no known version, or misses a value its version requires.
        /// </returns>
        public static bool TryDeserialize(
            string? rawPersonalData,
            [NotNullWhen(true)] out VideoManifestPersonalData? personalData)
        {
            personalData = null;

            if (rawPersonalData is null)
                return false;

            try
            {
                using var document = JsonDocument.Parse(rawPersonalData);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object ||
                    !root.TryGetProperty("v", out var version) ||
                    version.ValueKind != JsonValueKind.String)
                    return false;

                personalData = version.GetString() switch
                {
                    "1" => root.Deserialize(ManifestJsonSerializerContext.Default.PersonalData1Dto) is
                        {
                            CliName: { } clientName,
                            CliV: { } clientVersion,
                            SrcName: { } sourceProviderName,
                            SrcVId: { } sourceVideoId
                        }
                        ? new VideoManifestPersonalData(clientName, clientVersion, sourceProviderName, sourceVideoId, null, null)
                        : null,
                    "2" => root.Deserialize(ManifestJsonSerializerContext.Default.PersonalData2Dto) is
                        {
                            Cn: { } clientName,
                            Cv: { } clientVersion
                        } dto
                        ? new VideoManifestPersonalData(clientName, clientVersion, dto.Sn, dto.Sid, dto.Ch, dto.Pl)
                        : null,
                    _ => null
                };
                return personalData is not null;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        // Methods.
        public override bool Equals(object? obj)
        {
            if (ReferenceEquals(this, obj)) return true;
            if (obj is not VideoManifestPersonalData other) return false;
            return GetType() == other.GetType() &&
                   string.Equals(ClientName, other.ClientName, StringComparison.Ordinal) &&
                   string.Equals(ClientVersion, other.ClientVersion, StringComparison.Ordinal) &&
                   string.Equals(SourceChannelId, other.SourceChannelId, StringComparison.Ordinal) &&
                   string.Equals(SourcePlaylistId, other.SourcePlaylistId, StringComparison.Ordinal) &&
                   string.Equals(SourceProviderName, other.SourceProviderName, StringComparison.Ordinal) &&
                   string.Equals(SourceVideoId, other.SourceVideoId, StringComparison.Ordinal);
        }

        public override int GetHashCode() =>
            string.GetHashCode(ClientName, StringComparison.Ordinal) ^
            string.GetHashCode(ClientVersion, StringComparison.Ordinal) ^
            string.GetHashCode(SourceChannelId, StringComparison.Ordinal) ^
            string.GetHashCode(SourcePlaylistId, StringComparison.Ordinal) ^
            string.GetHashCode(SourceProviderName, StringComparison.Ordinal) ^
            string.GetHashCode(SourceVideoId, StringComparison.Ordinal);

        /// <summary>
        /// Write the personal data as version 2, leaving out the optional values without a value.
        /// </summary>
        /// <returns>The personal data as a JSON string.</returns>
        public string Serialize()
        {
            var dto = new PersonalData2Dto(
                ClientName,
                ClientVersion,
                SourceProviderName,
                SourceVideoId,
                SourceChannelId,
                SourcePlaylistId);
            return JsonSerializer.Serialize(dto, ManifestJsonSerializerContext.Default.PersonalData2Dto);
        }
    }
}
