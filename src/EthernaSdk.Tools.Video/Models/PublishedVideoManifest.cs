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
using System.Collections.Generic;
using System.Linq;

namespace Etherna.Sdk.Tools.Video.Models
{
    public class PublishedVideoManifest(
        SwarmReference reference,
        VideoManifest? manifest,
        ValidationError[] validationErrors,
        Version? schemaVersion = null)
    {
        // Properties.
        public VideoManifest? Manifest { get; } = manifest;
        public SwarmReference Reference { get; } = reference;

        /// <summary>
        /// The manifest schema version declared by the published document, when detectable.
        /// </summary>
        public Version? SchemaVersion { get; } = schemaVersion;

        public IReadOnlyCollection<ValidationError> ValidationErrors { get; } = validationErrors;
        
        // Methods.
        public override bool Equals(object? obj)
        {
            if (ReferenceEquals(this, obj)) return true;
            if (obj is not PublishedVideoManifest other) return false;
            return GetType() == other.GetType() &&
                   Reference.Equals(other.Reference) &&
                   EqualityComparer<VideoManifest?>.Default.Equals(Manifest, other.Manifest) &&
                   EqualityComparer<Version?>.Default.Equals(SchemaVersion, other.SchemaVersion) &&
                   ValidationErrors.SequenceEqual(other.ValidationErrors);
        }

        public override int GetHashCode()
        {
            var hashCode = new HashCode();
            hashCode.Add(Reference);
            hashCode.Add(Manifest);
            hashCode.Add(SchemaVersion);
            foreach (var validationError in ValidationErrors)
                hashCode.Add(validationError);
            return hashCode.ToHashCode();
        }
    }
}