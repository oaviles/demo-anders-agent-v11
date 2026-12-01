## Objective

This repository is for building and maintaining a Microsoft Foundry agent that can be added to Microsoft Copilot Studio as a connected agent. The agent should provide a focused capability that a Copilot Studio agent can invoke and receive responses from through the Activity protocol.

A .NET 10 hosted agent built with Microsoft Agent Framework, based on Microsoft's
[C# hosted-agent sample](https://github.com/microsoft-foundry/foundry-samples/tree/main/samples/csharp/hosted-agents/agent-framework/hello-world).
It answers general questions and summarizes user-provided text; no company data,
external tools, or business policies are configured. Customize its instructions
in `src\StudioAgent\Program.cs` for your use case.

**Status:** Source and deployment configuration are provided. No Azure resources
are provisioned by building or testing this repository. Deployment and connection
to your Copilot Studio environment are separate steps below.

## Copilot Studio integration requirements

The agent and its Foundry project must meet the requirements for Copilot Studio to connect and use it:

- Create the agent in the **new Microsoft Foundry portal**. Agents created in the previous portal aren't supported by this connection.
- Enable the agent's **Activity protocol endpoint**. This endpoint isn't enabled by default; Copilot Studio may connect without it, but calls to the agent fail at runtime.
- Make the Foundry project endpoint and agent ID available when configuring the connection in Copilot Studio.
- Ensure the connecting user has access to the Foundry project. Copilot Studio uses a Microsoft Entra ID user login for this connection.

The implementation in this repository should therefore keep the agent callable through the Activity protocol and document any project-specific setup needed to enable that endpoint and grant access.

## How it connects

Copilot Studio calls the Foundry agent's public **Activity** endpoint. Foundry
translates Activity requests to the hosted agent's **Responses** implementation.
The host provides `/responses`, streaming, conversation history, `/readiness`,
and platform telemetry through Microsoft's hosting libraries. It does not need
a custom Bot Framework adapter or an HTTP API exposed directly to Copilot Studio.

The [Copilot Studio guide](https://learn.microsoft.com/en-us/microsoft-copilot-studio/add-agent-foundry-agent)
requires enabling Activity programmatically. `tools\ConfigureStudio` does that
using C#, the documented Foundry REST API, and Microsoft Entra authentication.
It preserves existing authorization schemes, version routing, and other protocols,
and reads the agent back to confirm Activity and Responses are enabled.

This integration and some SDK packages are **preview**, not a production-readiness
claim. Use agents in the **new Foundry portal**, not legacy Assistants/persistent
agents with `asst_...` IDs.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).
- [Azure Developer CLI](https://learn.microsoft.com/en-us/azure/developer/azure-developer-cli/install-azd),
  its `microsoft.foundry` extension, and Azure CLI.
- A subscription with hosted-agent availability and model quota in your chosen
  region. `azure.yaml` defaults to the official sample's `gpt-5.4-mini` deployment;
  review its model/version/SKU/capacity before provisioning.
- Permissions to provision resources and assign roles if creating a project.
  Deployers need **Foundry Project Manager** at the project scope. The identity
  used by the Copilot Studio connection needs **Foundry Agent Consumer** or
  another role permitting endpoint invocation. Older UI may use Azure AI role names.
- A Copilot Studio agent using the standard harness and generative orchestration,
  with access to the preview Foundry connection.

Sign in yourself before Azure operations:

```powershell
az login
azd auth login
azd extension install microsoft.foundry
```

Never put tokens or API keys in the repository. The C# applications use
`DefaultAzureCredential`: Azure CLI credentials locally and platform-provided
agent identity when hosted. Endpoint authorization must allow Azure RBAC
(`AzureRbac`, also called `Entra`); the configuration tool does not change it.

## Build and test without Azure

From the repository root:

```powershell
dotnet build FoundryStudioAgent.slnx
dotnet test FoundryStudioAgent.slnx --no-build
```

Tests use a fake HTTP transport and credential for endpoint configuration; they
do not call a model or verify a live Copilot Studio connection.

## Run locally with an existing Foundry project

Set process environment variables in the same terminal used to start the agent:

```powershell
$env:FOUNDRY_PROJECT_ENDPOINT = "https://<account>.services.ai.azure.com/api/projects/<project>"
$env:AZURE_AI_MODEL_DEPLOYMENT_NAME = "<your-deployed-model-name>"
dotnet run --project src\StudioAgent
```

The endpoint is a **project** URL, not a model or agent URL. The deployment name
must already exist in that project. `.env` files are not loaded automatically.
In another terminal:

```powershell
Invoke-WebRequest http://localhost:8088/readiness
$reply = Invoke-RestMethod http://localhost:8088/responses -Method Post `
  -ContentType "application/json" `
  -Body '{"input":"Summarize in one sentence: This agent is written in C# and hosted in Microsoft Foundry.","stream":false}'
$reply.output | ConvertTo-Json -Depth 20
```

For a follow-up, send `previous_response_id` with `$reply.id`. The framework
manages history; local in-process history is lost when the host restarts.
Stop the host with Ctrl+C. Do not expose the local development port publicly.

## Deploy to Foundry

`azure.yaml` uses **code deployment** (`dotnet_10`, `StudioAgent.dll`), so Docker
and an Azure Container Registry are not required. Deployment creates an immutable
agent version. Do not run `azd ai agent init` over this completed project: it can
create a second service instead of updating the existing one.

For a **new project**, review the official
[code deployment guide](https://learn.microsoft.com/en-us/azure/foundry/agents/how-to/deploy-hosted-agent-code),
then initialize an environment in this existing azd project:

```powershell
azd env new dev
azd env set AZURE_SUBSCRIPTION_ID "<subscription-guid>"
azd env set AZURE_LOCATION "<supported-region>"
azd env set AZURE_AI_PROJECT_NAME "<new-project-name>"
azd env set AZURE_AI_MODEL_DEPLOYMENT_NAME "gpt-5.4-mini"
azd provision
```

Provisioning incurs Azure charges and can create Foundry resources, a model
deployment, and monitoring resources. Review the plan before accepting it.
Do not set the extension-managed `AI_PROJECT_DEPLOYMENTS` variable manually;
edit `services.ai-project.deployments` in `azure.yaml` instead.

For an **existing project**, use the same environment setup but skip provisioning
if no infrastructure changes are needed. Set `AZURE_AI_PROJECT_ENDPOINT`,
`AZURE_AI_PROJECT_ID` (the actual project ARM resource ID), and `AZURE_TENANT_ID`
with `azd env set`, and set `AZURE_AI_MODEL_DEPLOYMENT_NAME` to your existing
deployment. Do not infer the ARM ID from the endpoint URL.

After provisioning, confirm those endpoint, ARM ID, tenant, and model values with
`azd env get-values` (do not share its output; environments may contain secrets).
Then:

```powershell
azd deploy anders-a-studio
azd ai agent show --output json
azd ai agent invoke anders-a-studio "Summarize what you can help with."
```

Wait for the version to become active before connecting Studio. The hosted
agent receives `FOUNDRY_PROJECT_ENDPOINT` automatically; do not redeclare reserved
`FOUNDRY_*` variables in `azure.yaml`.

### Enable Activity after deployment

Set the project endpoint from your deployment output, then run:

```powershell
$env:FOUNDRY_PROJECT_ENDPOINT = "https://<account>.services.ai.azure.com/api/projects/<project>"
dotnet run --project tools\ConfigureStudio -- anders-a-studio
```

The tool sends `PATCH {project-endpoint}/agents/anders-a-studio?api-version=v1`
with `application/merge-patch+json`, enabling `activity` and `responses` under
`agent_endpoint.protocol_configuration`. It does not enable anonymous access or
add Teams/Bot Service authorization. Run it again after redeployments if endpoint
configuration changes. It exits nonzero on authentication, HTTP, or verification
failure; successful configuration is not an end-to-end Studio test.

## Deploy with GitHub Actions

The workflow in `.github\workflows\deploy-foundry.yml` builds and tests pull
requests. Relevant pushes to `main` and manual runs on `main` also deploy
`studio-assistant`, enable and verify Activity, and smoke-test the Responses
protocol. Deployments are serialized and never cancel an in-progress deployment.
Manual runs from other branches only validate the code.

The workflow is **deploy-only**: first provision your Foundry project and model,
then complete the initial deployment using the preceding instructions. It does
not run `azd provision`, create Azure infrastructure, or modify your Copilot
Studio connection. Each deployment creates a new agent version and the smoke
test incurs model usage charges. Activity readback and a Responses invocation
do not replace an end-to-end test in Copilot Studio.

### One-time GitHub and Azure setup

1. In GitHub **Settings > Environments**, create `foundry-production`. Restrict
   deployment branches to `main` and configure required reviewers if available
   for your repository. An environment name alone does not enforce approvals.
2. Create a Microsoft Entra application/service principal for GitHub Actions
   and create a client secret. No federated identity credential is required.
3. Assign the deployment identity the **Foundry User** and **Contributor** roles
   on the target Foundry project, as specified by the
   [Foundry code-deployment CI/CD guide](https://learn.microsoft.com/en-us/azure/foundry/agents/quickstarts/set-up-cicd-hosted-agent?pivots=azd).
   Complete initial provisioning/agent identity setup with the deployment
   permissions described earlier; do not grant subscription-wide access just
   to run this pipeline.
4. Under `foundry-production`, add an **environment secret** named
   `AZURE_CREDENTIALS` containing valid JSON with these exact property names:

   ```json
   {
     "clientSecret": "<service-principal-client-secret-value>",
     "subscriptionId": "<subscription-guid>",
     "tenantId": "<tenant-guid>",
     "clientId": "<application-client-id>"
   }
   ```

   Use the client secret **value**, not its secret ID. Paste the complete JSON
   into GitHub's secret editor; never commit it to the repository. Rotate the
   secret before it expires and update `AZURE_CREDENTIALS` when rotating.
5. Add the following **environment variables** under `foundry-production`:

| Variable | Value |
| --- | --- |
| `AZURE_LOCATION` | Location of the existing Foundry project. |
| `AZURE_AI_PROJECT_ENDPOINT` | HTTPS project URL ending in `/api/projects/<project>`. |
| `AZURE_AI_PROJECT_ID` | Actual ARM resource ID of that project. |
| `AZURE_AI_MODEL_DEPLOYMENT_NAME` | Existing model deployment name used by the agent. |

These variables are non-secret configuration; authentication values come only
from `AZURE_CREDENTIALS`. Do not copy an entire local `.azure` environment into
GitHub. The workflow passes the secret to `azure/login`, reads the subscription
and tenant from the authenticated Azure CLI account, shares Azure CLI
authentication with `azd`, and lets the C# configuration tool authenticate
through `DefaultAzureCredential`. It also saves `FOUNDRY_PROJECT_ENDPOINT` in the
azd environment so the agent's `ai-project` dependency can be validated without
reprovisioning. It does not request `id-token: write`;
pull-request validation has no Azure credentials or deployment environment access.

After merging the workflow into `main`, open **Actions > Deploy agent to Microsoft
Foundry > Run workflow**, select `main`, and approve the environment deployment
if prompted. Verify the deployment, Activity configuration, and smoke-test steps
succeed, then test the connected agent in Studio. GitHub-hosted runners must be
able to reach your project's endpoints; a private-only project requires a runner
with the appropriate private-network connectivity.

## Connect in Copilot Studio

1. Open the main agent's **Agents** page and choose **Add an agent**.
2. Under **Connect to an external agent**, select **Microsoft Foundry**.
3. Create or select a connection using the **Foundry project endpoint** above,
   authenticated with an identity authorized on that project. Select **Next**.
4. Set **Name** to `Anders A Studio`. Suggested **Description**:
   "Answers general knowledge questions and summarizes text provided by the user.
   Use for concise explanations or summaries, not company records or live data."
5. Set **Agent Id** to the new Foundry agent name **`anders-a-studio`** (not a
   version, ARM resource ID, `asst_...` ID, or project endpoint).
6. Select **Add Agent**, then test in Studio:
   "Use Anders A Studio to summarize: Our team builds C# agents on Foundry."
   Confirm the trace shows the connected agent was invoked and inspect its answer.
7. Test a follow-up and verify conversations stay isolated between users before
   publishing the parent agent.

The Foundry portal may still list only Responses and A2A after Activity is
enabled; that omission is expected. Use the configuration tool's readback and
an actual Studio invocation, not the portal list alone, to confirm integration.

## Troubleshooting and operational boundaries

| Symptom | Action |
| --- | --- |
| Studio 400: endpoint does not support activity | Run the C# configuration tool against the exact project and agent used by the connection. |
| Studio 404: version not found | Use an active agent from the new Foundry portal; verify project URL and agent name. |
| 401/403 | Renew your sign-in, check the connection identity and project RBAC, and check private-network restrictions. Do not disable authorization. |
| Model 404 | Check that `AZURE_AI_MODEL_DEPLOYMENT_NAME` is the deployment name in the selected project, not just a model catalog name. |
| `azd` reports not logged in | Run `azd auth login` yourself, then retry. Local compilation does not need Azure authentication. |
| Configuration succeeds but Studio fails | Readback verifies configuration only. Inspect the Studio trace, active hosted version, caller permissions, and network reachability. |

Review instructions, data sharing, prompt-injection behavior, conversation
isolation, costs, and quality for your scenario. Foundry hosting may export traces
to Application Insights; restrict access and configure retention/redaction before
handling sensitive data. This sample has no enterprise knowledge or action tools
and makes no guarantees about model answer accuracy.

## References

- [Connect to a Foundry agent from Copilot Studio](https://learn.microsoft.com/en-us/microsoft-copilot-studio/add-agent-foundry-agent)
- [Configure protocols and authorization](https://learn.microsoft.com/en-us/azure/foundry/agents/how-to/configure-agent)
- [Hosted runtime contract and Activity translation](https://learn.microsoft.com/en-us/azure/foundry/agents/concepts/hosted-agent-contract)
- [Host Microsoft Agent Framework agents](https://learn.microsoft.com/en-us/azure/foundry/how-to/develop/framework-hosted-agents)
