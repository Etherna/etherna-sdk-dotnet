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

using Etherna.Authentication;
using Etherna.Sdk.Users.Gateway.Clients;
using Etherna.SwarmSdk;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Net.Http;
using System.Threading;

// ReSharper disable CheckNamespace
namespace Etherna.Sdk.Users
{
    public static class EthernaUserClientsBuilderExtensions
    {
        [SuppressMessage("Design", "CA1054:URI-like parameters should not be strings")]
        public static IEthernaUserClientsBuilder AddEthernaGatewayClient(
            this IEthernaUserClientsBuilder builder,
            SwarmClients apiCompatibility = SwarmClients.Beehive,
            bool dryMode = false,
            string gatewayBaseUrl = EthernaUserClientsBuilder.DefaultGatewayUrl,
            SwarmClientTimeouts? timeouts = null)
        {
            ArgumentNullException.ThrowIfNull(builder);
            
            // Register client.
            var gatewayBaseUri = new Uri(gatewayBaseUrl, UriKind.Absolute);
            builder.Services.AddSingleton<ISwarmClient>(serviceProvider =>
            {
                var httpClientFactory = serviceProvider.GetService<IHttpClientFactory>()!;
                var httpClient = httpClientFactory.CreateClient(builder.HttpClientName);

                // The swarm client bounds each call by the class of its operation, and refuses an HttpClient whose
                // timeout is shorter than any bound. The factory builds a new instance at every call, so lifting
                // the timeout here leaves the consumer's one to the instances of the REST clients.
                httpClient.Timeout = Timeout.InfiniteTimeSpan;
                
                return new SwarmClient(
                    nodeUrl: gatewayBaseUri,
                    apiCompatibility: apiCompatibility,
                    httpClient: httpClient,
                    isDryMode: dryMode,
                    timeouts: timeouts);
            });
            builder.Services.AddSingleton<IEthernaUserGatewayClient>(serviceProvider =>
            {
                var httpClientFactory = serviceProvider.GetService<IHttpClientFactory>()!;
                var httpClient = httpClientFactory.CreateClient(builder.HttpClientName);
                
                return new EthernaUserGatewayClient(
                    serviceProvider.GetRequiredService<IEthernaOpenIdConnectClient>(),
                    gatewayBaseUri,
                    httpClient,
                    dryMode);
            });

            // Request the default api scope of the service at sign in, unless the sign in has custom scopes.
            builder.TryAddEthernaUserDefaultApiScope(EthernaScopes.UserApiGateway);

            return builder;
        }
    }
}