# External tools

This directory contains executable tools. Each tool folder contains a `tool.json` manifest, an executable entry point, and any dependencies required by that tool.

The stdio provider discovers tools one directory level below this directory. Discovery validates manifests but does not start processes. A process starts only when the tool is invoked.

Set `LATTICE_TOOLS_DIR` to use a different external-tool root. External manifests declare `command` and optional fixed `arguments`, plus their model-facing inputs, permissions, intents, observation bindings, and verification capabilities.

The bundled examples are ordinary external processes:

- `calculator`: exact decimal arithmetic.
- `unit-converter`: length, mass, volume, and time conversions.
- `web-search`: public web search through DDGS.
- `web-page-fetch`: bounded retrieval of public HTML and plain-text pages.

Install Python 3 and make `python` available on `PATH`. The calculator, unit converter, and page fetcher use the standard library. Web search requires the dependency in `tools/web-search/requirements.txt`.

For the separate client-executed function contracts, see [client-tools](../client-tools/README.md). External tools and client tools are discovered independently; the stdio provider never loads client contracts.
