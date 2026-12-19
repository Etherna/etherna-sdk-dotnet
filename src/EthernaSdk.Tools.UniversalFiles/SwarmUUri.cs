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
using System.Linq;

namespace Etherna.Sdk.Tools.UniversalFiles
{
    [SuppressMessage("Design", "CA1054:URI-like parameters should not be strings")]
    public class SwarmUUri(
        SwarmUri uri,
        UUriKind allowedUriKinds = UUriKind.All)
        : UUri(uri.ToString(), GetUriKind(uri.ToString()) & allowedUriKinds)
    {
        // Consts.
        internal const string SchemePrefix = "bzz://";

        // Public static methods.
        /// <summary>
        /// Combine Swarm uris as a base and the uris relative to it: a relative uri is appended to the directory of
        /// the combination, an absolute one replaces it, so the last absolute uri is kept, and a rooted path keeps the
        /// reference. As an online uri, a Swarm one is a directory only with a trailing '/': without it it is a file,
        /// whose last segment a relative uri replaces.
        /// </summary>
        /// <param name="uris">The uris to combine, from the first one</param>
        /// <returns>The combined uri</returns>
        /// <exception cref="ArgumentOutOfRangeException">The list of uris is empty</exception>
        public static SwarmUUri Combine(params SwarmUUri[] uris)
        {
            ArgumentNullException.ThrowIfNull(uris);
            if (uris.Length == 0)
                throw new ArgumentOutOfRangeException(nameof(uris), "Empty uri list");

            var combined = uris[0];
            foreach (var uri in uris.Skip(1))
            {
                var directoryEnd = combined.OriginalUri.AsSpan().LastIndexOf(SwarmAddress.Separator) + 1;
                var directory = combined.OriginalUri[..directoryEnd];
                combined = uri.UriKind == UUriKind.OnlineAbsolute ?
                    uri :
                    new SwarmUUri(
                        directory.Length == 0 ? //a relative file, without a directory
                            new SwarmUri(uri.OriginalUri, System.UriKind.Relative) :
                            SwarmUri.Combine(directory, uri.OriginalUri));
            }

            return combined;
        }

        /// <summary>
        /// Build a Swarm uri with every uri kind allowed, the default of the constructor. A uri restricted to some
        /// kinds is built with the constructor.
        /// </summary>
        /// <param name="uri">The Swarm uri. An address can have its scheme, <c>bzz://</c></param>
        /// <returns>The uri, with the kind it is</returns>
        /// <exception cref="ArgumentException">The uri has the scheme, and no valid address after it</exception>
        public static SwarmUUri FromString(string uri)
        {
            ArgumentNullException.ThrowIfNull(uri);

            return uri.StartsWith(SchemePrefix, StringComparison.OrdinalIgnoreCase) ?
                new SwarmUUri(new SwarmAddress(uri[SchemePrefix.Length..])) :
                new SwarmUUri(uri);
        }

        public static UUriKind GetUriKind(string uri)
        {
            ArgumentNullException.ThrowIfNull(uri);
            return SwarmReference.IsValidReference(uri.Split(SwarmAddress.Separator)[0])
                ? UUriKind.OnlineAbsolute
                : UUriKind.OnlineRelative;
        }

        // Implicit conversion operator methods.
        /// <summary>
        /// Convert a string to a Swarm uri with every uri kind allowed, as <see cref="FromString"/>. A string converts
        /// to a <see cref="SwarmUri"/> too, but C# doesn't chain two user-defined conversions.
        /// </summary>
        public static implicit operator SwarmUUri(string uri) => FromString(uri);

        // Methods.
        public override string ToString() =>
            UriKind == UUriKind.OnlineAbsolute ? //a relative uri has no scheme
                SchemePrefix + OriginalUri :
                OriginalUri;

        // Protected methods.
        protected internal override UUriKind GetUriKindHelper(string uri) => GetUriKind(uri);

        protected internal override UUri? TryGetParentDirectoryAsAbsoluteUri(UUri absoluteUri) =>
            throw new InvalidOperationException("Swarm doesn't implement concept of directories");

        protected internal override UUri UriToAbsoluteUri(
            string originalUri,
            string? baseDirectory,
            UUriKind uriKind)
        {
            ArgumentNullException.ThrowIfNull(originalUri);

            // Resolve absolute url.
            switch (uriKind)
            {
                case UUriKind.OnlineAbsolute:
                    return new SwarmUUri(new SwarmAddress(originalUri).ToString(), UUriKind.OnlineAbsolute);

                case UUriKind.OnlineRelative:
                    if (baseDirectory is null)
                        throw new ArgumentNullException(nameof(baseDirectory),
                            "Base directory can't be null with relative original uri");

                    if ((GetUriKind(baseDirectory) & UUriKind.Absolute) == 0)
                        throw new InvalidOperationException(
                            "If uri kind is relative, base directory must be absolute");
                    
                    //the base directory is a directory only with a trailing '/', otherwise its last segment is replaced
                    var baseAddress = new SwarmAddress(baseDirectory);
                    var swarmUri = new SwarmUri(originalUri, System.UriKind.Relative);
                    var swarmAddress = swarmUri.ToSwarmAddress(new SwarmAddress(
                        baseAddress.Reference,
                        baseAddress.Path[..(baseAddress.Path.AsSpan().LastIndexOf(SwarmAddress.Separator) + 1)]));
            
                    return new SwarmUUri(swarmAddress.ToString(), UUriKind.OnlineAbsolute);

                default: throw new InvalidOperationException("Can't find a valid uri kind");
            }
        }
    }
}