#!/usr/bin/env bash
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
framework="$(dirname "$here")/Cube/Cube.csproj"
app="$(mktemp -d)/Shop"
port="${CUBE_INSTALL_PORT:-8765}"

cp -r "$here/skeleton" "$app"
sed -i "s#{{CUBE_PROJECT}}#$framework#" "$app/Shop.csproj"
cd "$app"

echo "== dotnet build"
dotnet build --nologo -v quiet
echo "== migrate:migrate"
./bin/Debug/net10.0/Shop migrate:migrate
echo "== models:generate"
./bin/Debug/net10.0/Shop models:generate
test -f Models/Product.g.cs || { echo "models:generate wrote no Models/Product.g.cs" >&2; exit 1; }

echo "== dotnet build, with a controller using the generated model"
cp -r "$here/after-generation/." "$app/"
dotnet build --nologo -v quiet

echo "== web:serve $port"
./bin/Debug/net10.0/Shop web:serve "$port" &
server=$!
trap 'kill "$server" 2>/dev/null || true' EXIT

curl --silent --fail --retry 30 --retry-connrefused --retry-delay 1 --output /dev/null "http://localhost:$port/products"
curl --silent --fail --data "name=Desk" "http://localhost:$port/products" > /dev/null
listed="$(curl --silent --fail "http://localhost:$port/products")"
echo "GET /products: $listed"
grep -q '"name":"Desk"' <<< "$listed" || { echo "the product saved through the API is not listed" >&2; exit 1; }

echo "== installation test passed"
