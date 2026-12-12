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
using Etherna.Sdk.Gateway.GenClients;
using Etherna.Sdk.Users.Gateway.Models;
using Etherna.SwarmSdk.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Users.Gateway.Clients
{
    public sealed class EthernaUserGatewayClient : IEthernaUserGatewayClient
    {
        // Fields.
        private readonly ResourcesClient generatedResourcesClient;
        private readonly SystemClient generatedSystemClient;
        private readonly UsersClient generatedUsersClient;

        // Constructor.
        public EthernaUserGatewayClient(
            IEthernaOpenIdConnectClient authenticatedUser,
            Uri baseUrl,
            HttpClient httpClient)
        {
            ArgumentNullException.ThrowIfNull(authenticatedUser);
            ArgumentNullException.ThrowIfNull(baseUrl);

            AuthenticatedUser = authenticatedUser;
            generatedResourcesClient = new(baseUrl.AbsoluteUri, httpClient);
            generatedSystemClient = new(baseUrl.AbsoluteUri, httpClient);
            generatedUsersClient = new(baseUrl.AbsoluteUri, httpClient);
        }

        // Properties.
        public IEthernaOpenIdConnectClient AuthenticatedUser { get; }

        // Methods.
        public async Task<IDictionary<SwarmReference, bool>> AreResourcesDownloadFundedAsync(
            IEnumerable<SwarmReference> references,
            CancellationToken cancellationToken = default) =>
            (await generatedResourcesClient.AreofferedAsync(
                references.Select(r => r.ToString()),
                cancellationToken).ConfigureAwait(false))
            .ToDictionary(pair => new SwarmReference(pair.Key), pair => pair.Value);

        public Task<string> BuyPostageBatchAsync(
            BzzValue amount,
            int depth,
            string? label = null,
            CancellationToken cancellationToken = default) =>
            generatedUsersClient.BatchesPostAsync(depth, amount.ToPlurString(), label, cancellationToken);

        public Task<bool> DefundResourceDownloadAsync(
            SwarmReference reference,
            CancellationToken cancellationToken = default) =>
            generatedResourcesClient.OffersDeleteAsync(reference.ToString(), cancellationToken);

        public Task FundResourceDownloadAsync(
            SwarmReference reference,
            CancellationToken cancellationToken = default) =>
            generatedResourcesClient.OffersPostAsync(reference.ToString(), cancellationToken);

        public async Task<UserCredit> GetCurrentUserCreditAsync(
            CancellationToken cancellationToken = default) =>
            new(await generatedUsersClient.Credit2Async(cancellationToken).ConfigureAwait(false));

        public async Task<XDaiValue> GetDownloadBytePriceAsync(
            CancellationToken cancellationToken = default) =>
            XDaiValue.FromWeiString(await generatedSystemClient.Byteprice2Async(cancellationToken).ConfigureAwait(false));

        public async Task<IEnumerable<SwarmReference>> GetDownloadFundedResourcesByUserAsync(
            CancellationToken cancellationToken = default) =>
            (await generatedUsersClient.OfferedResourcesAsync(cancellationToken).ConfigureAwait(false))
            .Select(reference => new SwarmReference(reference));

        public async Task<IEnumerable<string>> GetUsersFundingResourceDownloadAsync(
            SwarmReference reference,
            CancellationToken cancellationToken = default) =>
            await generatedResourcesClient.OffersGetAsync(reference.ToString(), cancellationToken).ConfigureAwait(false);

        public async Task<WelcomePack> GetWelcomePackInfoAsync(
            CancellationToken cancellationToken = default) =>
            new(await generatedUsersClient.WelcomeGetAsync(cancellationToken).ConfigureAwait(false));

        public Task RequireWelcomePackAsync(
            CancellationToken cancellationToken = default) =>
            generatedUsersClient.WelcomePostAsync(cancellationToken);

        public async Task<PostageBatchId?> TryGetNewPostageBatchIdFromPostageRefAsync(
            string postageReferenceId,
            CancellationToken cancellationToken = default)
        {
            try
            {
                return await generatedSystemClient.PostageBatchRefAsync(
                    postageReferenceId,
                    cancellationToken).ConfigureAwait(false);
            }
            // While the purchase is pending the gateway answers without a batch id, and the generated client
            // reports that empty answer as an error carrying a success status.
            catch (EthernaGatewayApiException e) when (e.StatusCode is 200 or 204 or 404)
            {
                return null;
            }
        }
    }
}
