# What the build scripts share, for them to source: the luxos-build container, whose volume luxos-build-cache keeps the
# work and the caches of the builds, and what runs in it. $LUXOS_CACHE names a folder of the volume that keeps the work
# and the caches of this build apart from the builds of other checkouts; only the downloaded packages are shared.

repo=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
cache=/cache${LUXOS_CACHE:+/$LUXOS_CACHE}
panel_repository=ghcr.io/luxhpa/luxos-panel
container=(docker run --rm --privileged -v "$repo:/src:ro" -v luxos-build-cache:/cache)

# Stops when a version is not N.N.N.
check_version() {
  if [[ ! $1 =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    echo "The version is not N.N.N: $1" >&2
    exit 2
  fi
}

# Makes the image of the build container and its volume, with the folders given by their path in the cache of the build.
prepare_container() {
  docker build -t luxos-build "$repo/build"
  docker volume create luxos-build-cache >/dev/null
  "${container[@]}" --entrypoint mkdir luxos-build -p "$cache/workspace" "${@/#/$cache/}"
}

# Runs a build of mkosi.
# mkosi_build <folder of the configuration> <output folder> <name of its cache> [mkosi argument...]
mkosi_build() {
  local folder=$1 output=$2 name=$3
  shift 3
  "${container[@]}" luxos-build \
    --directory="/src/$folder" \
    --output-directory="$output" \
    --cache-directory="$cache/$name" \
    --workspace-directory="$cache/workspace" \
    --package-cache-directory=/cache/packages \
    --incremental=yes \
    --force \
    "$@" \
    build
}

# Builds the initrd of an image and puts it in the tree that goes into the image, $cache/<prefix>stage, with the CA
# certificate that verifies the update bundles, $LUXOS_KEYS/ca.cert.pem (keys/ of the repository by default).
# build_stage <folder of the image> <prefix of its folders in the cache>
build_stage() {
  local keys
  keys=$(cd "${LUXOS_KEYS:-$repo/keys}" && pwd)
  mkosi_build "$1/initrd" "$cache/$2initrd" "incremental-$2initrd"
  "${container[@]}" -v "$keys/ca.cert.pem:/keys/ca.cert.pem:ro" -e STAGE="$cache/$2stage" -e INITRD="$cache/$2initrd" \
    --entrypoint bash luxos-build -c '
    rm -rf "$STAGE"
    mkdir -p "$STAGE/boot" "$STAGE/usr/lib/lux/rauc"
    cp "$INITRD/initrd.cpio.zst" "$STAGE/boot/initrd.img"
    cp /keys/ca.cert.pem "$STAGE/usr/lib/lux/rauc/ca.cert.pem"'
}

# Builds the image of the panel from this repository and the library repositories luxdesign and luxapi, cloned next to
# it, and names it $panel_repository:<version>. The platforms are the ones of docker build, as linux/amd64,linux/arm64.
# build_panel <version> <platforms> [docker build argument...]
build_panel() (
  version=$1
  platforms=$2
  shift 2
  context=$(mktemp -d)
  trap 'rm -rf "$context"' EXIT
  mkdir "$context/luxos"
  for source in "$repo/panel" "$repo/installer" "$repo/../luxapi" "$repo/../luxdesign"; do
    target=$context/$(basename "$source")
    [[ $source == "$repo/../"* ]] || target=$context/luxos/$(basename "$source")
    rsync -a --exclude bin --exclude obj --exclude .git --exclude .dev --exclude .DS_Store "$source/" "$target/"
  done
  docker build --platform "$platforms" --build-arg VERSION="$version" -f "$context/luxos/panel/Dockerfile" \
    -t "$panel_repository:$version" "$@" "$context"
)

# Builds the image of the panel for one architecture and puts it in a tree that goes into a slot, as the archive that
# the first boot loads into Docker, with its name.
# panel_archive <version> <architecture, amd64 or arm64> <root folder>
panel_archive() {
  local image=$panel_repository:$1 folder=$3/usr/lib/lux/panel
  build_panel "$1" "linux/$2"
  mkdir -p "$folder"
  docker save --output "$folder/luxos-panel.tar" "$image"
  echo "$image" >"$folder/image"
}

# Publishes a .NET program of this repository, self-contained, with the licenses of the .NET runtime inside it, of the
# Geist fonts and of the Lucide icons. The library repository luxdesign is cloned next to this one.
# publish <project> <runtime> <root folder> <folder of the program in it> <package name of the licenses>
publish() {
  local project=$1 runtime=$2 root=$3 folder=$4 name=$5
  mkdir -p "$root"
  docker run --rm -v "$repo:/src/luxos:ro" -v "$(cd "$repo/../luxdesign" && pwd -P):/src/luxdesign:ro" \
    -v "$root:/out" -v luxos-install-nuget:/root/.nuget \
    -e PROJECT="$project" -e RUNTIME="$runtime" -e FOLDER="$folder" -e NAME="$name" mcr.microsoft.com/dotnet/sdk:10.0 bash -c '
    set -euo pipefail
    mkdir /build
    tar -C /src --exclude=bin --exclude=obj --exclude=.git -cf - luxos/installer luxdesign | tar -C /build -xf -
    dotnet publish "/build/luxos/$PROJECT" -c Release -r "$RUNTIME" --self-contained -p:DebugType=embedded \
      -o "/out/$FOLDER" -v quiet
    licenses=/out/usr/share/doc/$NAME/licenses
    mkdir -p "$licenses/dotnet" "$licenses/geist" "$licenses/lucide"
    cp /build/luxdesign/LuxHPA.Design/Fonts/OFL.txt "$licenses/geist/"
    cp /build/luxdesign/LuxHPA.Design/Icons/lucide/LICENSE "$licenses/lucide/"
    cp /usr/share/dotnet/LICENSE.txt /usr/share/dotnet/ThirdPartyNotices.txt "$licenses/dotnet/"
    chmod -R u=rwX,go=rX /out'
}
