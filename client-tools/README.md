# Client tools

This directory contains function contracts advertised by the OpenAI-compatible server and executed by the connected client. They are not external processes and do not implement `ITool`.

Each immediate child directory contains only a `tool.json` descriptor. A client manifest has no `command`, `arguments`, `main.py`, or executable entry point. Its folder location establishes that the execution owner is the client.

The server loads these descriptors alongside external tools and exposes their function schemas and declared intents. It does not execute them. A connected client is responsible for implementing the advertised function with its own workspace, process, approval, and permission APIs, then returning the tool result through the normal tool-call continuation flow.

Set `LATTICE_CLIENT_TOOLS_DIR` to use a different client-contract root. The default is `./client-tools`, relative to the server's working directory. External executable tools remain under `./tools` and are configured independently with `LATTICE_TOOLS_DIR`.

## Bundled contracts

- `client-process`: generic process execution contract.
- `client-generated-program` and `client-run-generated-program`: save and run generated source through client capabilities.
- `read-file`, `create-file`, `edit-file`, `delete-file`, `move-file`, `list-directory`, `find-files`, `search-files`, and `create-directory`: focused workspace operations.
- `client-test-diagnostics` and `client-test-results`: bounded interpretation of client-reported .NET test output.

The manifest format is shared with external tools for descriptor metadata: protocol version, stable ID, name, description, inputs, permissions, intents, observation bindings, and verification capabilities. Execution-specific fields belong only to external tool manifests.
