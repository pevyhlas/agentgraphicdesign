# Optional flow configuration

Unset values and absent files use the ordinary protocol. These settings do not grant
authority or weaken verification. Engineering policy lives in the constitution.

## Configuration
- review-host: github
- review-publishers: bot:359838583
- review-owner: user:115473806

- adoption-manifest-sha256: 5d9d379632a361d26f5f3a630632603f702ab303b56bde62590bcbaf5f6fd390

## Meaning

The independent publisher is `pevyhlas-agents-reviews[bot]`. The owner is `pevyhlas`.
The maker `pevyhlas-agents[bot]` cannot supply either verdict. See the constitution
for the project rule on PR comments. Product-Kit itself reads submitted reviews only.

Adoption-gate keys (all optional; used by `.prdkit/scripts/bash/check-adoption.sh`, a
one-line CI step that verifies the reviewed adoption contract): `adoption-pin` records
the expected kit submodule commit (full 40-hex), `adoption-manifest-sha256` the expected
manifest hash, and `adoption-source` the kit source path when it is not `.product-kit`.
Add them to the Configuration section above and update them together on every kit bump.

Product-Kit v3.14.1 (source commit `4a964bb8e5e71477cca5e2627027fc2f93af561f`) is
vendored in copy mode. There is no gitlink or `adoption-pin`; clones and CI need no kit
checkout. Upgrade from the public tag with `init.sh --upgrade --copy`, preserve project
policy, and update the manifest hash and third-party notices in the same change.
