#!/usr/bin/env bash
# Imports the signing key of Issun's own Flatpak repository from the
# FLATPAK_SIGNING_KEY secret into this runner's GnuPG, for linux.yml's Flatpak
# job and build.yml's repository job, and writes its fingerprint to the step's
# output. The key has to be the one whose public half the bundles carry,
# src/Issun.Linux/flatpak/issun-repo.gpg, or Flatpak would refuse the builds.
set -euo pipefail
if [ -z "${FLATPAK_SIGNING_KEY:-}" ]; then
  echo "::error::The FLATPAK_SIGNING_KEY secret is empty."
  exit 1
fi
printf '%s\n' "$FLATPAK_SIGNING_KEY" | gpg --batch --import 2>&1
fingerprint=$(gpg --list-secret-keys --with-colons | awk -F: '/^fpr/ {print $10; exit}')
public=$(gpg --with-colons --show-keys src/Issun.Linux/flatpak/issun-repo.gpg | awk -F: '/^fpr/ {print $10; exit}')
echo "The secret's key is $fingerprint, and issun-repo.gpg is $public."
if [ "$fingerprint" != "$public" ]; then
  echo "::error::FLATPAK_SIGNING_KEY isn't the key whose public half is issun-repo.gpg."
  exit 1
fi
echo "fingerprint=$fingerprint" >> "$GITHUB_OUTPUT"
