# Optional flow configuration

Unset values and absent files use the ordinary protocol. These settings do not grant
authority or weaken verification. Engineering policy lives in the constitution.

## Configuration
- review-host: github
- review-publishers: bot:359838583
- review-owner: user:115473806

- adoption-manifest-sha256: 2500ce063f0f4c3a07a0419cbe5610a168d7809040b81b4055486cd1e412f333

## Meaning

The independent publisher is `pevyhlas-agents-reviews[bot]`. The owner is `pevyhlas`.
The maker `pevyhlas-agents[bot]` cannot supply either verdict. See the constitution
for the project rule on PR comments. Product-Kit itself reads submitted reviews only.

Adoption-gate keys (all optional; used by `.prdkit/scripts/bash/check-adoption.sh`, a
one-line CI step that verifies the reviewed adoption contract): `adoption-pin` records
the expected kit submodule commit (full 40-hex), `adoption-manifest-sha256` the expected
manifest hash, and `adoption-source` the kit source path when it is not `.product-kit`.
Add them to the Configuration section above and update them together on every kit bump.

Product-Kit v3.1.5 (source commit `2ffad1d81364c12d794fff18b7b52f96157c1c9e`) is
vendored in copy mode. There is no gitlink or `adoption-pin`; clones and CI need no kit
checkout. Upgrade from the public tag with `init.sh --upgrade --copy`, preserve project
policy, and update the manifest hash and third-party notices in the same change.
