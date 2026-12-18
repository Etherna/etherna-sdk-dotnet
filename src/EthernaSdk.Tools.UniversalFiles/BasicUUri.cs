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
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Etherna.Sdk.Tools.UniversalFiles
{
    [SuppressMessage("Design", "CA1054:URI-like parameters should not be strings")]
    public class BasicUUri(
        string uri,
        UUriKind allowedUriKinds = UUriKind.All)
        : UUri(uri, GetUriKind(uri) & allowedUriKinds)
    {
        // Public static methods.
        /// <summary>
        /// Combine uris as a base and the uris relative to it: a relative uri is appended to the combination, an
        /// absolute one replaces it, so the last absolute uri is kept. The uris must have a domain in common, local or
        /// online. When they can only be online they are combined as online uris: as with the base directory of
        /// <see cref="UUri.ToAbsoluteUri"/>, a uri is a directory only with a trailing '/', otherwise it is a file
        /// whose last segment a relative uri replaces, and a rooted path keeps the host. Otherwise they are combined
        /// as paths, without assuming a domain.
        /// </summary>
        /// <param name="uris">The uris to combine, from the first one</param>
        /// <returns>The combined uri, with the kinds of the domains both uris can be in</returns>
        /// <exception cref="ArgumentOutOfRangeException">The list of uris is empty</exception>
        /// <exception cref="InvalidOperationException">A uri is local and the previous ones online, or the other way
        /// round</exception>
        public static BasicUUri Combine(params BasicUUri[] uris)
        {
            ArgumentNullException.ThrowIfNull(uris);
            if (uris.Length == 0)
                throw new ArgumentOutOfRangeException(nameof(uris), "Empty uri list");

            var combined = uris[0];
            foreach (var uri in uris.Skip(1))
            {
                // The uris must have a domain in common, local or online.
                var domains = GetDomains(combined.UriKind) & GetDomains(uri.UriKind);
                if (domains == UUriKind.None)
                    throw new InvalidOperationException(
                        $"Can't combine {uri.OriginalUri} with {combined.OriginalUri}: one is local and the other online");

                // Combine them.
                if ((uri.UriKind & UUriKind.Relative) == 0) //a uri that can only be absolute replaces the combination
                    combined = uri;
                else if (domains == UUriKind.Online) //as online uris
                {
                    var onlineKind = combined.UriKind & UUriKind.Online;
                    combined = new BasicUUri(
                        uri.OriginalUri is ['/', ..] ?
                            (onlineKind == UUriKind.OnlineAbsolute ?
                                new Uri(combined.OriginalUri, System.UriKind.Absolute).GetLeftPart(UriPartial.Authority) :
                                "") + uri.OriginalUri :
                            GetOnlineDirectory(combined.OriginalUri, onlineKind) + uri.OriginalUri,
                        onlineKind);
                }
                else //as paths, without assuming a domain: a rooted path replaces the combination
                    combined = new BasicUUri(
                        (uri.UriKind & UUriKind.LocalAbsolute) != 0 ?
                            uri.OriginalUri :
                            combined.OriginalUri.TrimEnd('/', Path.DirectorySeparatorChar) + '/' + uri.OriginalUri,
                        domains);
            }

            return combined;
        }

        /// <summary>
        /// Build a uri with every uri kind allowed, the default of the constructor. A uri restricted to some kinds is
        /// built with the constructor.
        /// </summary>
        /// <param name="uri">The uri</param>
        /// <returns>The uri, with the kinds it can be</returns>
        public static BasicUUri FromString(string uri) => new(uri);

        public static UUriKind GetUriKind(string uri)
        {
            ArgumentNullException.ThrowIfNull(uri);

            var uriKind = UUriKind.None;

            if (uri.Length > 0)
            {
                //test online absolute
                if (Uri.TryCreate(uri, System.UriKind.Absolute, out var onlineAbsUriResult) &&
                    (onlineAbsUriResult.Scheme == Uri.UriSchemeHttp || onlineAbsUriResult.Scheme == Uri.UriSchemeHttps))
                    uriKind |= UUriKind.OnlineAbsolute;

                //test online relative
                if (Uri.TryCreate(uri, System.UriKind.Relative, out _))
                    uriKind |= UUriKind.OnlineRelative;

                //test local absolute and relative
                if ((uriKind & UUriKind.OnlineAbsolute) == 0)
                {
                    uriKind |= Path.IsPathRooted(uri) ?
                        UUriKind.LocalAbsolute :
                        UUriKind.LocalRelative;
                }
            }

            return uriKind;
        }

        // Implicit conversion operator methods.
        /// <summary>
        /// Convert a string to a uri with every uri kind allowed, as <see cref="FromString"/>.
        /// </summary>
        public static implicit operator BasicUUri(string uri) => FromString(uri);

        // Protected methods.
        protected internal override UUriKind GetUriKindHelper(string uri) => GetUriKind(uri);

        protected internal override UUri? TryGetParentDirectoryAsAbsoluteUri(UUri absoluteUri)
        {
            ArgumentNullException.ThrowIfNull(absoluteUri);
            
            switch (absoluteUri.UriKind)
            {
                case UUriKind.LocalAbsolute:
                    var dirName = Path.GetDirectoryName(absoluteUri.OriginalUri);
                    return dirName is null ? null :
                        new BasicUUri(dirName, UUriKind.LocalAbsolute);

                case UUriKind.OnlineAbsolute:
                    //built from the parsed uri: the original one can have a query, or characters the segments escape
                    var onlineUri = new Uri(absoluteUri.OriginalUri, System.UriKind.Absolute);
                    var segments = onlineUri.Segments;
                    return segments.Length == 1 ? null : //if it's already root, return null
                        new BasicUUri(
                            onlineUri.GetLeftPart(UriPartial.Authority) + string.Concat(segments[..^1]),
                            UUriKind.OnlineAbsolute);

                default: throw new InvalidOperationException("Invalid absolute uri kind. It should be well defined and absolute");
            }
        }

        protected internal override UUri UriToAbsoluteUri(
            string originalUri,
            string? baseDirectory,
            UUriKind uriKind)
        {
            ArgumentNullException.ThrowIfNull(originalUri);
            
            // Verify base directory is absolute.
            if ((uriKind & UUriKind.Relative) != 0 &&
                baseDirectory != null &&
                (GetUriKind(baseDirectory) & UUriKind.Absolute) == 0)
                throw new InvalidOperationException("If uri kind can be relative and base directory is present, it must be absolute");
            
            // Resolve absolute url.
            return uriKind switch
            {
                UUriKind.LocalAbsolute =>
                    RuntimeInformation.IsOSPlatform(OSPlatform.Windows) &&
                    !Path.IsPathFullyQualified(originalUri) && //Ex: "/test"
                    baseDirectory is not null && Path.IsPathFullyQualified(baseDirectory) ?
                        new BasicUUri(Path.GetFullPath(originalUri, baseDirectory), UUriKind.LocalAbsolute) : //take unit from base directory
                        new BasicUUri(Path.GetFullPath(originalUri), UUriKind.LocalAbsolute),

                UUriKind.LocalRelative =>
                    new BasicUUri(
                        Path.GetFullPath(
                            originalUri,
                            baseDirectory is not null ?
                                Path.GetFullPath(baseDirectory) : //GetFullPath is required when on windows baseDirectory is a root path without unit name. Ex: "/test"
                                Directory.GetCurrentDirectory()),
                        UUriKind.LocalAbsolute),

                UUriKind.OnlineAbsolute => new BasicUUri(
                    new Uri(originalUri, System.UriKind.Absolute).ToString(),
                    UUriKind.OnlineAbsolute),

                UUriKind.OnlineRelative => new BasicUUri(
                    new Uri(
                        new Uri(baseDirectory!, System.UriKind.Absolute),
                        string.Join('/', originalUri.Split('/', '\\').Select(Uri.EscapeDataString))).ToString(),
                    UUriKind.OnlineAbsolute),

                _ => throw new InvalidOperationException("Can't find a valid uri kind")
            };
        }

        // Helpers.
        /// <summary>
        /// The domains, local and online, a uri of the given kinds can be in
        /// </summary>
        private static UUriKind GetDomains(UUriKind uriKind) =>
            ((uriKind & UUriKind.Local) != 0 ? UUriKind.Local : UUriKind.None) |
            ((uriKind & UUriKind.Online) != 0 ? UUriKind.Online : UUriKind.None);

        /// <summary>
        /// The directory of an online uri: the uri itself with a trailing '/', its parent otherwise, since a client
        /// can't tell a file from a directory (RFC 3986)
        /// </summary>
        private static string GetOnlineDirectory(string uri, UUriKind uriKind)
        {
            var path = uriKind == UUriKind.OnlineAbsolute ?
                new Uri(uri, System.UriKind.Absolute).GetLeftPart(UriPartial.Path) :
                uri;
            return path[..(path.AsSpan().LastIndexOf('/') + 1)];
        }
    }
}