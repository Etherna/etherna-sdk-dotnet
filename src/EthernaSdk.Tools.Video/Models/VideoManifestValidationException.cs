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

namespace Etherna.Sdk.Tools.Video.Models
{
    /// <summary>
    /// The values of a video manifest break the rules of its schema version, as a text over its limit
    /// </summary>
    public class VideoManifestValidationException : Exception
    {
        // Constructors.
        public VideoManifestValidationException() { }

        public VideoManifestValidationException(string message)
            : base(message) { }

        public VideoManifestValidationException(string message, Exception innerException)
            : base(message, innerException) { }

        public VideoManifestValidationException(IReadOnlyCollection<ValidationError> validationErrors)
            : base($"The video manifest is not valid. {string.Join(". ", validationErrors.Select(e => e.ErrorMessage))}")
        {
            ValidationErrors = validationErrors;
        }

        // Properties.
        /// <summary>
        /// Every rule the manifest breaks, as the errors of a published manifest
        /// </summary>
        public IReadOnlyCollection<ValidationError> ValidationErrors { get; } = [];
    }
}
