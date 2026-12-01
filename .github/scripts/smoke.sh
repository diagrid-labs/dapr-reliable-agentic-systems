#!/usr/bin/env bash
# Runs one smoke check for one demo in CI: smoke.sh <apphost-test|aspire-run> <Demo>.
# The shared dapr-smoke workflow runs it from the repo root with DEMO_CI=true, after dapr init and the
# Aspire CLI install, and with the shared scripts in .ci-shared/ci/.
set -euo pipefail

kind="$1"
demo="$2"

# Every AppHost starts the Diagrid Dev Dashboard (dapr-dev-dashboard resource), so install it the way the
# demo READMEs tell presenters to. It needs no login. The install script asks the GitHub API for the latest
# release, which is rate limited for anonymous calls, so on failure resolve the latest tag with git instead.
install_url="https://raw.githubusercontent.com/diagridio/dev-dashboard/main/scripts/install.sh"
if ! curl -sSL "$install_url" | sh; then
  latest="$(git ls-remote --tags --refs https://github.com/diagridio/dev-dashboard.git 'v*' \
    | sed 's|.*refs/tags/||' | grep -E '^v[0-9]+\.[0-9]+\.[0-9]+$' | sort -V | tail -n1)"
  echo "Installing the Dev Dashboard $latest without the GitHub API"
  curl -sSL "$install_url" | VERSION="$latest" sh
fi
export PATH="$HOME/.local/bin:$PATH"
diagrid-dev-dashboard --version

case "$kind" in
  apphost-test)
    dotnet test --project "$demo/$demo.SmokeTests"
    ;;
  aspire-run)
    .ci-shared/ci/aspire-run-check.sh "$demo/$demo.AppHost/$demo.AppHost.csproj" 300
    ;;
  *)
    echo "Unknown smoke kind: $kind" >&2
    exit 2
    ;;
esac
