# demo-anders-agent-v11

## Objective

This repository is for building and maintaining a Microsoft Foundry agent that can be added to Microsoft Copilot Studio as a connected agent. The agent should provide a focused capability that a Copilot Studio agent can invoke and receive responses from through the Activity protocol.

## Copilot Studio integration requirements

The agent and its Foundry project must meet the requirements for Copilot Studio to connect and use it:

- Create the agent in the **new Microsoft Foundry portal**. Agents created in the previous portal aren't supported by this connection.
- Enable the agent's **Activity protocol endpoint**. This endpoint isn't enabled by default; Copilot Studio may connect without it, but calls to the agent fail at runtime.
- Make the Foundry project endpoint and agent ID available when configuring the connection in Copilot Studio.
- Ensure the connecting user has access to the Foundry project. Copilot Studio uses a Microsoft Entra ID user login for this connection.

The implementation in this repository should therefore keep the agent callable through the Activity protocol and document any project-specific setup needed to enable that endpoint and grant access.

## Reference

- [Connect to a Microsoft Foundry agent from Copilot Studio](https://learn.microsoft.com/en-us/microsoft-copilot-studio/add-agent-foundry-agent)
