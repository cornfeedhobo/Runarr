# Deploy Runarr

Run the source build commands from the repository root. Both container
deployments store settings, credentials, job history and SQLite data in `/config`.
Keep one instance per database. Set up authentication in the UI before
exposing Runarr to other users.

The container includes `ffprobe`. For a standalone installation, put
`ffprobe` on Runarr's PATH for audio checks. To probe `.strm` files, use a
build that supports `-/i` and `-max_redirects`, such as FFmpeg 9.1.
For proxied streams, make sure that `ffprobe -protocols` lists `libcurl`.

Mount completed downloads read-only and register the local path under
Settings → Media Management. If Sonarr sees a different path, add a
Remote Path Mapping for that application. Two Sonarr containers can
both report `/downloads` and map it to separate Runarr mounts.

## Outbound proxy

Under Settings → General → Proxy, enable **Use Proxy** and enter the
HTTP, SOCKS4 or SOCKS5 server. Runarr applies the same rules to API
requests, `.strm` probes, email and error reports.

- To proxy local destinations too, clear **Bypass Proxy for Local Addresses**
  and leave **Ignored Addresses** empty.
- To connect directly to specific hosts, list their names, wildcard
  subdomains or IP ranges under **Ignored Addresses**. IP ranges match
  literal IP addresses only. List hostnames separately.
- Runarr sends syslog over UDP. If the syslog server requires a proxy,
  Runarr disables syslog and logs a warning.

## Published releases

Each release includes one Linux image tag for AMD64 and ARM64. The Helm
chart uses that tag, so each node pulls its own architecture.
Download self-contained archives for Linux and macOS (x64 and ARM64),
Windows (x64), and `SHA256SUMS` from
[GitHub Releases](https://github.com/cornfeedhobo/Runarr/releases).
The macOS and Windows downloads are unsigned.

Replace `0.1.0` with a published version. The image and chart tags omit the
leading `v`.

```sh
version=0.1.0
docker pull "ghcr.io/cornfeedhobo/runarr:$version"
docker buildx imagetools inspect "ghcr.io/cornfeedhobo/runarr:$version"
helm upgrade --install runarr oci://ghcr.io/cornfeedhobo/runarr/helm \
  --version "$version" --wait
kubectl port-forward svc/runarr 9797:9797
```

Helm pulls the chart directly from GHCR. The packaged chart is also attached
to each GitHub Release.

## Docker Compose

```sh
docker compose -f deploy/compose/docker-compose.yml up -d --wait
curl -fsS http://127.0.0.1:9797/ping
```

Open [Runarr](http://127.0.0.1:9797). Compose binds to loopback only.
Run the same command after updating the checkout. To stop Runarr and keep
the named volume, run `docker compose -f deploy/compose/docker-compose.yml down`.

## Helm from source

Build and push a tagged image to a registry your cluster can pull from.
Replace the example registry and tag for each release.
For mixed architectures, use a Buildx builder that supports both platforms.

```sh
image=registry.example.com/runarr:0.1.0
docker buildx build --platform linux/amd64,linux/arm64 -t "$image" --push .
helm upgrade --install runarr deploy/helm/runarr --set-string image="$image" --wait
kubectl port-forward svc/runarr 9797:9797
```

For a local kind cluster, load the Compose image and use the chart defaults.

```sh
docker compose -f deploy/compose/docker-compose.yml build
kind load docker-image runarr:local
helm upgrade --install runarr deploy/helm/runarr --wait
```

The chart creates a ClusterIP Service and a single-replica Deployment with
the `Recreate` strategy. The default 1 GiB ReadWriteOnce claim uses the
cluster's default storage class. Helm keeps the claim on uninstall.
To reuse it, set `persistence.existingClaim=runarr-config` for release
`runarr`. The volume must be writable by UID or GID 1654.

See [values.yaml](https://github.com/cornfeedhobo/Runarr/blob/main/deploy/helm/runarr/values.yaml) for storage, pull secrets and
resource settings.

## Publishing a release

Push a stable tag such as `v0.1.0` to trigger the [release workflow](https://github.com/cornfeedhobo/Runarr/blob/main/.github/workflows/release.yml).
It uses the repository's `GITHUB_TOKEN` to publish to GHCR and GitHub Releases.

For anonymous pulls, make both GHCR packages public after the first release.
Forks use their own repository name and owner for image and chart paths.

## Publishing documentation

Set **Settings → Pages → Build and deployment → Source** to **GitHub Actions**.
Allow deployments from `main` if the `github-pages` environment has restrictions.
The Documentation workflow publishes changes to the docs, this guide and the
OpenAPI schema on `main`. You can also run it manually.
