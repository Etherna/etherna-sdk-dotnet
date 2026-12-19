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
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Etherna.Sdk.Tools.UniversalFiles
{
    [SuppressMessage("Design", "CA1054:URI-like parameters should not be strings")]
    public abstract class UUri
    {
        // Constructor.
        protected UUri(
            string uri,
            UUriKind uriKind)
        {
            if (string.IsNullOrWhiteSpace(uri))
                throw new ArgumentException("Uri cannot be null or white spaces", nameof(uri));

            OriginalUri = uri;
            UriKind = uriKind;

            // Final check.
            if (UriKind == UUriKind.None)
                throw new ArgumentException("Invalid uri with allowed uri types", nameof(uri));
        }

        // Properties.
        [SuppressMessage("Design", "CA1056:URI-like properties should not be strings")]
        public string OriginalUri { get; }
        public UUriKind UriKind { get; }

        // Static methods.
        /// <summary>
        /// Read a uri whose type is not known, as one that a user writes: an address on Swarm with its scheme,
        /// <c>bzz://REFERENCE[/PATH]</c>, and otherwise a path or a url. Without the scheme an address is a path: it can't
        /// be told from a relative one.
        /// </summary>
        /// <param name="uri">The uri</param>
        /// <param name="uuri">A <see cref="SwarmUUri"/> or a <see cref="BasicUUri"/>, with every kind it can be. Null when
        /// the uri is not valid</param>
        /// <returns>False when the uri is blank, or has the scheme of Swarm and no valid address after it</returns>
        public static bool TryParse([NotNullWhen(true)] string? uri, [NotNullWhen(true)] out UUri? uuri)
        {
            if (string.IsNullOrWhiteSpace(uri))
                uuri = null;
            else if (uri.StartsWith(SwarmUUri.SchemePrefix, StringComparison.OrdinalIgnoreCase))
                uuri = SwarmAddress.TryParse(
                    uri[SwarmUUri.SchemePrefix.Length..],
                    CultureInfo.InvariantCulture,
                    out var address) ?
                    new SwarmUUri(address) :
                    null;
            else
                uuri = new BasicUUri(uri);

            return uuri is not null;
        }

        // Methods.
        public override bool Equals(object? obj)
        {
            if (ReferenceEquals(this, obj)) return true;
            if (obj is not UUri uuriObj) return false;
            return GetType() == uuriObj.GetType() &&
                   OriginalUri == uuriObj.OriginalUri &&
                   UriKind == uuriObj.UriKind;
        }

        public override int GetHashCode() =>
            OriginalUri.GetHashCode(StringComparison.InvariantCulture) ^
            UriKind.GetHashCode();

        /// <summary>
        /// Get current uri as an absolute uri
        /// </summary>
        /// <param name="allowedUriKinds">Optional restrictions for original uri kind</param>
        /// <param name="baseDirectory">Optional base directory, required for online relative uri</param>
        /// <returns>Absolute uri and uri kind</returns>
        public UUri ToAbsoluteUri(
            UUriKind allowedUriKinds = UUriKind.All,
            string? baseDirectory = null)
        {
            // Define actual allowed uri kinds.
            var actualAllowedUriKinds = UriKind & allowedUriKinds;

            // Check with base directory.
            if ((actualAllowedUriKinds & UUriKind.Relative) != 0 &&
                baseDirectory is not null)
            {
                var baseDirectoryUriKind = GetUriKindHelper(baseDirectory) & UUriKind.Absolute;

                actualAllowedUriKinds &= baseDirectoryUriKind switch
                {
                    UUriKind.LocalAbsolute => UUriKind.Local,
                    UUriKind.OnlineAbsolute => UUriKind.Online,
                    _ => throw new InvalidOperationException("Base directory can only be absolute"),
                };
            }

            // Checks.
            //none allowed uri kinds.
            if (actualAllowedUriKinds == UUriKind.None)
                throw new InvalidOperationException("Can't identify a valid uri kind");
            
            //local and online ambiguity
            if ((actualAllowedUriKinds & UUriKind.Local) != 0 &&
                (actualAllowedUriKinds & UUriKind.Online) != 0)
                throw new InvalidOperationException("Unable to distinguish between local and online uri. Try to restrict allowed uri kinds");

            //check if it could be an online relative uri, and base directory is null
            if ((actualAllowedUriKinds & UUriKind.OnlineRelative) != 0 &&
                baseDirectory is null)
                throw new InvalidOperationException("Can't resolve online relative uri. Specify a base directory");

            // Resolve with handler.
            /*
             * At this point we know what the exact uri kind is:
             * - if uri can be local absolute, then it can't be a relative or an online uri.
             * - if uri can be online absolute, then it can't be a relative or a local uri.
             * - if uri can be local relative, then it can't be an absolute or an online relative.
             *   This because if online relative was an option, it already verified presence of a base directory.
             *   And if base directory is present and valid, it already defined if uri is local or online.
             * - if uri can be online relative, then it can't be an absoulute or a local relative.
             *   It implies that a base directory must be present, and this implies same previous considerations.
             */
            return UriToAbsoluteUri(OriginalUri, baseDirectory, actualAllowedUriKinds);
        }

        /// <summary>
        /// The uri as a user writes it, which <see cref="TryParse"/> reads: <see cref="OriginalUri"/>, with the scheme of
        /// Swarm before an address. A url has here the credentials it carries, as in <see cref="OriginalUri"/>
        /// </summary>
        public override string ToString() => OriginalUri;

        /// <summary>
        /// Get parent directory as an absolute uri
        /// </summary>
        /// <param name="allowedUriKinds">Optional restrictions for original uri kind</param>
        /// <param name="baseDirectory">Optional base directory, required for online relative uri</param>
        /// <returns>Parent directory absolute uri and its kind</returns>
        public UUri? TryGetParentDirectoryAsAbsoluteUri(
            UUriKind allowedUriKinds = UUriKind.All,
            string? baseDirectory = null)
        {
            var absoluteUri = ToAbsoluteUri(allowedUriKinds, baseDirectory);
            return TryGetParentDirectoryAsAbsoluteUri(absoluteUri);
        }
        
        // Protected methods.
        protected internal abstract UUriKind GetUriKindHelper(string uri);

        protected internal abstract UUri? TryGetParentDirectoryAsAbsoluteUri(UUri absoluteUri);
        
        protected internal abstract UUri UriToAbsoluteUri(
            string originalUri,
            string? baseDirectory,
            UUriKind uriKind);
    }
}
