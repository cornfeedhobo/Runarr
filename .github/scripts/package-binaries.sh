#!/usr/bin/env bash
set -euo pipefail

version=${1:?Expected a release version}
[[ $version =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]
export RUNARR_VERSION="$version"
test -s _output/UI/index.html
mkdir -p _artifacts/release

for rid in linux-x64 linux-arm64 osx-x64 osx-arm64 win-x64; do
	args=(-c Release -r "$rid" --self-contained -p:RuntimeIdentifiers="$rid" -p:SolutionDir="$PWD/src/")
	out="_output/net10.0/$rid/publish"
	dotnet publish src/NzbDrone.Console/Runarr.Console.csproj "${args[@]}" -f net10.0 -o "$out"
	dotnet publish src/NzbDrone.Update/Runarr.Update.csproj "${args[@]}" -f net10.0 -o "_output/Runarr.Update/net10.0/$rid/publish"
	if [[ $rid == win-* ]]; then
		dotnet publish src/NzbDrone/Runarr.csproj "${args[@]}" -f net10.0-windows \
			-p:EnableWindowsTargeting=true -o "_output/net10.0-windows/$rid/publish"
	else
		# The Unix assembly is loaded dynamically, outside the console project graph.
		dotnet publish src/NzbDrone.Mono/Runarr.Mono.csproj "${args[@]}" -f net10.0 -o "$out"
	fi

	./build.sh --packages --framework net10.0 --runtime "$rid"
	archive="$PWD/_artifacts/release/Runarr-$version-$rid"
	case "$rid" in
		linux-*)
			test -x "_artifacts/$rid/net10.0/Runarr/Runarr"
			tar -czf "$archive.tar.gz" -C "_artifacts/$rid/net10.0" Runarr
			;;
		osx-*)
			bundle="_artifacts/$rid-app/net10.0"
			sed -i "s/>10\.0\.0\.0</>$version</g" "$bundle/Runarr.app/Contents/Info.plist"
			test -x "$bundle/Runarr.app/Contents/MacOS/Runarr"
			tar -czf "$archive.tar.gz" -C "$bundle" Runarr.app
			;;
		win-*)
			test -s "_artifacts/$rid/net10.0/Runarr/Runarr.exe"
			(cd "_artifacts/$rid/net10.0" && zip -qr "$archive.zip" Runarr)
			;;
	esac
done
