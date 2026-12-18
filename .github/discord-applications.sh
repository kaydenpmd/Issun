# Writes discord-applications.props, which holds the IDs of Issun's Discord applications, from the DISCORD_APPLICATIONS secret, which holds the file whole. src/Issun.Core/Discord/DiscordApplication.cs says why the IDs stay out of the repository.
#
# Usage, in every job that builds Issun.Core, before anything builds:
#
#   - name: Put the Discord applications' IDs in place
#     env:
#       DISCORD_APPLICATIONS: ${{ secrets.DISCORD_APPLICATIONS }}
#     run: bash .github/discord-applications.sh
#
# Issun.Core.csproj stops a build without the file, and this check stops the job sooner, where an empty secret would otherwise reach MSBuild as a file that isn't XML.
set -euo pipefail
if [ -z "${DISCORD_APPLICATIONS:-}" ]; then
  echo "::error::The DISCORD_APPLICATIONS secret is missing or empty."
  exit 1
fi
printf '%s\n' "$DISCORD_APPLICATIONS" > discord-applications.props
