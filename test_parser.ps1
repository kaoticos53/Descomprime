. ./Descomprimir.ps1 -SourceDir test_workspace/source -DestDir test_workspace/destination

$items = Get-ArchiveItems "test_workspace/source/done/single_root.zip"
Write-Host "Parsed items count: $($items.Count)"
$root = Get-ArchiveRootStructure $items
Write-Host "Get-ArchiveRootStructure returned: '$root'"
