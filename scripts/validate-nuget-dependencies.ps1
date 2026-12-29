$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

foreach ($project in 'MimeKit', 'MimeKit.Cryptography') {
    $packageId = if ($project -eq 'MimeKit') { 'MimeKit.Core' } else { $project }
    $nuspec = Join-Path $root "nuget/$packageId.nuspec"
    [xml] $manifest = Get-Content -Raw $nuspec
    $groups = $manifest.package.metadata.dependencies.group

    $path = Join-Path $root "$project/$project.csproj"
    $json = dotnet package list --project $path --no-restore --include-transitive --format json
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to list dependencies for $path."
    }

    $frameworks = ($json | ConvertFrom-Json).projects.frameworks
    foreach ($group in $groups) {
        if ($group.targetFramework -notin $frameworks.framework) {
            throw "$nuspec has no matching restored target for $($group.targetFramework)."
        }
    }

    foreach ($framework in $frameworks) {
        $tfm = $framework.framework
        $group = @($groups | Where-Object targetFramework -eq $tfm)
        if ($group.Count -ne 1) {
            throw "$nuspec must have exactly one dependency group for $tfm."
        }

        # A nuspec can also declare a transitive package, e.g. CodePages from MimeKit.Core.
        $versions = @{}
        foreach ($package in $framework.transitivePackages) {
            $versions[$package.id] = $package.resolvedVersion
        }
        foreach ($package in $framework.topLevelPackages) {
            if ($package.autoReferenced) {
                continue
            }
            if ($package.id -notin $group.dependency.id) {
                throw "$nuspec ($tfm) is missing $($package.id) $($package.requestedVersion)."
            }
            $versions[$package.id] = $package.requestedVersion
        }

        foreach ($dependency in $group.dependency) {
            $id = $dependency.id
            if ($id -eq 'MimeKit.Core') {
                continue
            }
            if (!$versions.ContainsKey($id)) {
                throw "$nuspec ($tfm) declares $id, which is not a dependency of $project."
            }
            if ($dependency.version -ne $versions[$id]) {
                throw "$nuspec ($tfm) declares $id $($dependency.version), expected $($versions[$id])."
            }
        }
    }
    Write-Host "Verified $packageId dependencies for $($frameworks.framework -join ', ')."
}
