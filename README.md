<div align="center">

# Agent Graphic Design

### Give your agents a graphics editor.

[![CI](https://github.com/pevyhlas/agentgraphicdesign/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/pevyhlas/agentgraphicdesign/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![Status: experimental](https://img.shields.io/badge/status-experimental-orange.svg)](#status)

[Quickstart](#quickstart) · [MCP setup](#mcp-setup) · [Agent guide](docs/agent-guide.md) · [Reference](REFERENCE.md) · [Roadmap](docs/public-readiness.md)

</div>

Create, edit and export graphics through **MCP or the `agd` CLI**. AGD keeps vector documents
and layered pixel stills in reviewable project files, with one shared .NET engine behind both tools.

- **Vectors:** shapes, paths, text, layout, tokens and atomic edits.
- **Pixels:** layered RGBA8 stills, masks, region edits and PNG import.
- **Delivery:** SVG, PNG, JPEG and WebP; previews, contact sheets and asset drift checks.

- **Local first:** no account, database or product telemetry. Keep your sources in Git.

Use `agd design guide index` on experimental.3 or later for
[project families and incremental builds](docs/agent-guide.md#build-a-project)
and [runtime screenshot checks](docs/agent-guide.md#compare-runtime-captures).
Development builds of experimental.4 add `agd design guide web` for browser captures.
Use `agd design guide delivery` for [responsive exports](docs/delivery.md).
Experimental.5 adds offline galleries, PNG legibility checks and finer project reuse.

For 3D assets and renders, use [AgentBlender](https://github.com/pevyhlas/agentblender).

## Quickstart

Making a short film? Use `agd design guide film`
to [animate titles, mix tracks and resume a master](docs/agent-guide.md#production-and-delivery).
Experimental.15 adds [shared artwork and viewing-size review](docs/agent-guide.md#shared-artwork-and-viewing-size).

Reviewing a change? Use `agd design guide matrix`
to [compare screenshots by size, theme and state](docs/agent-guide.md#review-capture-matrices).

Working on existing assets? Start with
`agd design guide workflow` to [find a source from its runtime name and
preview a selected change](docs/agent-guide.md#trace-and-stage-assets).

For a layout you plan to revise, start with `agd design guide`. The
[semantic authoring example](docs/agent-guide.md#semantic-authoring) changes
one card title by name, checks the theme and exports a native snapshot. Try the
[sample files](examples/semantic/) and [editor schema](schemas/agd-design.schema.json).

### Requirements

Install **.NET SDK 10.0.113** ([SDK setup](REFERENCE.md#requirements)).

The tool packages are `PV.AgentGraphicDesign.Cli` and `PV.AgentGraphicDesign.Mcp`.
When upgrading a global install, check `dotnet tool list --global` first. If another
package ID provides `agd` or `agd-mcp`, uninstall that ID with
`dotnet tool uninstall --global <package-id>` before installing the new packages.

```sh
git clone https://github.com/pevyhlas/agentgraphicdesign.git
cd agentgraphicdesign
./scripts/install-local.sh       # installs agd and agd-mcp as global .NET tools

agd create my-design
agd add my-design.agd.json rectangle --width 100 --height 60 --fill "#336699"
agd validate my-design.agd.json
agd export my-design.agd.json --type svg --output output.svg
```

Add `~/.dotnet/tools` to `PATH` if needed. Follow the [agent guide](docs/agent-guide.md)
for the create → inspect → preview → export loop.

## MCP setup

Create a working directory for your designs, then give your MCP client a stdio entry:

```json
{
  "mcpServers": {
    "agd": {
      "command": "agd-mcp",
      "args": ["--working-directory", "/absolute/path/to/designs"]
    }
  }
}
```

Call `get_capabilities`, then read `agd://agent-guide`. MCP confines files to the chosen directory;
CLI has normal local-user access. See [client setup](REFERENCE.md#mcp-server) for PATH and SDK settings.

## Status

**Experimental.** [Download the prereleases](https://github.com/pevyhlas/agentgraphicdesign/releases)
or build from source. Only .NET 10 Linux x64 is qualified. APIs and formats can change.
See [components, visual review and animated sprites](docs/agent-guide.md#production-workflows),
[roadmap](docs/public-readiness.md),
[surface parity](docs/CLI_MCP_PARITY.md) and [changelog](CHANGELOG.md).

## Contributing and license

[Contributing](CONTRIBUTING.md) · [Brand artwork](docs/brand/README.md) · [Security](SECURITY.md) · [Product](specs/product.md) · [MIT](LICENSE)
· [Third-party notices](THIRD-PARTY-NOTICES.txt). Fork-safe GitHub-hosted CI;
[Product-Kit 3.14.1](https://github.com/pevyhlas/product-kit/releases/tag/v3.14.1) vendored, no submodule required.
