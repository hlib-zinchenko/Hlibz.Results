#!/usr/bin/env bash
# Checks the packed packages the way consumers get them, which the tests can't: they reference
# the source generator as a project analyzer. Builds, outside the repo, two projects that get
# Hlibz.Results only indirectly:
#   Shared  a class library referencing only Hlibz.Results.FluentValidation,
#   Api     a console app referencing only Shared,
# each declaring one error code, then runs Api: each assembly must carry the generated list of
# its codes, and an ErrorCodeCatalog of the assemblies Api references (ReferencedBy, from the
# generated lists, so Shared's must name it) must list both. The catalog throws for an assembly
# the generator didn't run on, so a generator that is missing from the package, doesn't load or
# doesn't reach an indirect consumer fails the check. Shared also turns CA1815 into an error and
# declares an error set without suppressing it: the package's suppressor must, or Shared won't
# build.
#
# Usage: check-packed-generator.sh <directory holding the .nupkg files>
set -euo pipefail

artifacts="$(cd "$1" && pwd)"
package="$(ls "$artifacts"/Hlibz.Results.[0-9]*.nupkg)"
version="$(basename "$package" .nupkg)"
version="${version#Hlibz.Results.}"

# The physical path: restore drops a project reference reached through a symlink (macOS /var).
work="$(cd "$(mktemp -d)" && pwd -P)"
trap 'rm -rf "$work"' EXIT
# Its own package cache: the packed version must never land in the machine-wide one.
export NUGET_PACKAGES="$work/packages"

# The packages only from the fresh pack; FluentValidation from nuget.org.
cat > "$work/nuget.config" <<EOF
<configuration>
  <packageSources>
    <clear />
    <add key="artifacts" value="$artifacts" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="artifacts">
      <package pattern="Hlibz.Results" />
      <package pattern="Hlibz.Results.*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
EOF

mkdir "$work/Shared" "$work/Api"

cat > "$work/Shared/Shared.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Hlibz.Results.FluentValidation" Version="$version" />
  </ItemGroup>
</Project>
EOF

cat > "$work/Shared/.editorconfig" <<'EOF'
root = true

[*.cs]
dotnet_diagnostic.CA1815.severity = error
EOF

cat > "$work/Shared/OrdersErrors.cs" <<'EOF'
using Hlibz.Results;

namespace Shared;

[Error("orders_1001", ResultStatus.Conflict, "The order is closed.")]
public sealed record OrderClosed(Guid OrderId) : Error;

public union CloseOrderError(OrderClosed);
EOF

cat > "$work/Api/Api.csproj" <<'EOF'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net11.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../Shared/Shared.csproj" />
  </ItemGroup>
</Project>
EOF

cat > "$work/Api/Program.cs" <<'EOF'
using System.Reflection;
using Hlibz.Results;
using Shared;

Assembly[] assemblies = [typeof(ApiDown).Assembly, typeof(OrderClosed).Assembly];
ErrorCodeCatalog catalog = new(ErrorCodeCatalog.ReferencedBy(typeof(ApiDown).Assembly));
catalog.Validate();
int[] listed = [.. assemblies.Select(assembly => assembly.GetCustomAttribute<ErrorManifestAttribute>()?.Errors.Count ?? -1)];
Result<int, CloseOrderError> closed = new OrderClosed(Guid.Empty);
string[] codes = [.. catalog.All.Select(error => error.Code)];
Console.WriteLine($"Errors listed per assembly: {string.Join(", ", listed)}; catalog: {string.Join(", ", codes)}; declared: {closed.DeclaredError?.Value}");
return listed.All(count => count == 1) && codes.Contains("api_1001") && codes.Contains("orders_1001") && closed.DeclaredError is not null ? 0 : 1;

[Error("api_1001", ResultStatus.Unavailable, "The API is down.")]
internal sealed record ApiDown : Error;
EOF

echo "Checking Hlibz.Results(.FluentValidation) $version from $artifacts"
dotnet run --project "$work/Api/Api.csproj"
