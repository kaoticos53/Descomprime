<#
.SYNOPSIS
    Script de descompresion recursiva inteligente para Windows usando 7-Zip.
.DESCRIPTION
    Este script busca archivos comprimidos (.zip, .rar, .7z, etc.) de forma jerárquica y determinista.
    Comprueba el espacio libre en el disco de destino antes de extraer.
    Si el archivo comprimido contiene una única carpeta raíz, se extrae directamente en el destino.
    De lo contrario, se crea una subcarpeta con el nombre del archivo.
    Preserva ficheros no comprimidos y desenvuelve subdirectorios redundantes únicos (Caso A).
    Procesa de manera atómica unidades de trabajo de primer nivel y las traslada a '<origen>/_done/'.
.PARAMETER SourceDir
    Directorio de origen que se recorrerá recursivamente. Por defecto es la carpeta actual.
.PARAMETER DestDir
    Directorio de destino donde se extraerán los archivos. Obligatorio.
.PARAMETER BufferMB
    Margen de espacio de seguridad adicional en MB a verificar en el disco destino. Por defecto 50MB.
#>

param (
    [string]$SourceDir = $PWD.Path,
    [string]$DestDir,
    [int]$BufferMB = 50,
    [int]$MaxThreads = [Environment]::ProcessorCount,
    [string[]]$PasswordList = @()
)

# --- CONFIGURACION Y PRERREQUISITOS ---
$ErrorActionPreference = "Stop"

# Buscar 7-Zip
$SevenZipPath = "C:\Program Files\7-Zip\7z.exe"
if (-not (Test-Path $SevenZipPath)) {
    $path7z = Get-Command 7z -ErrorAction SilentlyContinue
    if ($path7z) {
        $SevenZipPath = $path7z.Source
    } else {
        Write-Error "No se pudo encontrar 7z.exe en '$SevenZipPath' ni en el PATH de Windows. Por favor instala 7-Zip para continuar."
        exit 1
    }
}

# --- FUNCIONES AUXILIARES ---

# Determina si un archivo es una parte secundaria de un archivo dividido
function Is-SecondaryPart {
    param (
        [System.IO.FileInfo]$File
    )
    $ext = $File.Extension.ToLower()
    $name = $File.Name.ToLower()

    # 7z dividido: .7z.002, .7z.003... (el principal es .7z.001)
    if ($name -match '\.7z\.\d+$' -and -not $name.EndsWith('.7z.001')) {
        return $true
    }
    # rar dividido moderno: .part2.rar, .part02.rar... (el principal es .part1.rar o .part01.rar)
    if ($name -match '\.part(\d+)\.rar$') {
        $partNum = [int]$Matches[1]
        if ($partNum -ne 1) {
            return $true
        }
    }
    # rar dividido antiguo: .r00, .r01, .r02... (el principal es .rar)
    if ($ext -match '^\.r\d{2,}$') {
        return $true
    }
    # zip dividido: .z01, .z02... (el principal es .zip)
    if ($ext -match '^\.z\d{2,}$') {
        return $true
    }
    return $false
}

# Obtiene todas las partes asociadas a un archivo comprimido principal
function Get-ArchiveParts {
    param (
        [System.IO.FileInfo]$File
    )
    $parentDir = $File.Directory
    $name = $File.Name
    $parts = @($File)

    # Caso 1: .part1.rar o .part01.rar
    if ($name -match '^(.*)\.part\d+\.rar$') {
        $prefix = $Matches[1]
        $siblingFiles = Get-ChildItem -Path $parentDir.FullName -File
        foreach ($sibling in $siblingFiles) {
            if ($sibling.Name -match "^$([regex]::Escape($prefix))\.part\d+\.rar$") {
                if ($sibling.FullName -ne $File.FullName) {
                    $parts += $sibling
                }
            }
        }
    }
    # Caso 2: .7z.001
    elseif ($name -match '^(.*)\.7z\.001$') {
        $prefix = $Matches[1]
        $siblingFiles = Get-ChildItem -Path $parentDir.FullName -File
        foreach ($sibling in $siblingFiles) {
            if ($sibling.Name -match "^$([regex]::Escape($prefix))\.7z\.\d+$") {
                if ($sibling.FullName -ne $File.FullName) {
                    $parts += $sibling
                }
            }
        }
    }
    # Caso 3: .rar (partes antiguas .r00, .r01...)
    elseif ($File.Extension.ToLower() -eq ".rar") {
        $prefix = $File.BaseName
        $siblingFiles = Get-ChildItem -Path $parentDir.FullName -File
        foreach ($sibling in $siblingFiles) {
            $sibExt = $sibling.Extension.ToLower()
            if ($sibling.BaseName -eq $prefix -and $sibExt -match '^\.r\d{2,}$') {
                $parts += $sibling
            }
        }
    }
    # Caso 4: .zip (partes .z01, .z02...)
    elseif ($File.Extension.ToLower() -eq ".zip") {
        $prefix = $File.BaseName
        $siblingFiles = Get-ChildItem -Path $parentDir.FullName -File
        foreach ($sibling in $siblingFiles) {
            $sibExt = $sibling.Extension.ToLower()
            if ($sibling.BaseName -eq $prefix -and $sibExt -match '^\.z\d{2,}$') {
                $parts += $sibling
            }
        }
    }
    
    return $parts
}

# Obtiene el espacio libre disponible en bytes de la ruta destino
function Get-FreeSpace {
    param (
        [string]$Path
    )
    $absPath = [System.IO.Path]::GetFullPath($Path)
    
    if ($absPath.StartsWith("\\")) {
        try {
            $fso = New-Object -ComObject Scripting.FileSystemObject
            $folder = $fso.GetFolder($absPath)
            return $folder.Drive.FreeSpace
        } catch {
            Write-Warning "No se pudo determinar el espacio libre en la ruta de red: $absPath. Se continuara sin validar espacio."
            return [long]::MaxValue
        }
    } else {
        $root = [System.IO.Path]::GetPathRoot($absPath)
        try {
            $drive = New-Object System.IO.DriveInfo($root)
            if ($null -eq $drive.AvailableFreeSpace -or $drive.AvailableFreeSpace -eq "") {
                return [long]::MaxValue
            }
            return $drive.AvailableFreeSpace
        } catch {
            Write-Warning "No se pudo determinar el espacio libre para la unidad: $root. Se continuara sin validar espacio."
            return [long]::MaxValue
        }
    }
}

# Devuelve el nombre base limpio del comprimido (remueve .part1 de los archivos multipart)
function Get-CleanArchiveBaseName {
    param (
        [System.IO.FileInfo]$File
    )
    $name = $File.Name
    if ($name -match '^(.*)\.part\d+\.rar$') {
        return $Matches[1]
    }
    if ($name -match '^(.*)\.7z\.001$') {
        return $Matches[1]
    }
    return $File.BaseName
}

# Obtiene un nombre de directorio unico agregando un sufijo numerico si ya existe
function Get-UniqueDirectoryName {
    param (
        [string]$BaseDir,
        [string]$PreferredName
    )
    $targetPath = Join-Path $BaseDir $PreferredName
    if (-not (Test-Path $targetPath)) {
        return $PreferredName
    }
    
    $counter = 1
    $uniqueName = "${PreferredName}_$counter"
    while (Test-Path (Join-Path $BaseDir $uniqueName)) {
        $counter++
        $uniqueName = "${PreferredName}_$counter"
    }
    return $uniqueName
}

# Obtiene un nombre de archivo único con sufijo numérico incremental
function Get-UniqueFileName {
    param (
        [string]$BaseDir,
        [string]$PreferredFileName
    )
    $targetPath = Join-Path $BaseDir $PreferredFileName
    if (-not (Test-Path $targetPath)) {
        return $PreferredFileName
    }

    $baseName = [System.IO.Path]::GetFileNameWithoutExtension($PreferredFileName)
    $ext = [System.IO.Path]::GetExtension($PreferredFileName)

    $counter = 1
    $uniqueName = "${baseName}_$counter$ext"
    while (Test-Path (Join-Path $BaseDir $uniqueName)) {
        $counter++
        $uniqueName = "${baseName}_$counter$ext"
    }
    return $uniqueName
}

# Mueve de forma robusta el contenido de un directorio a otro usando operaciones de archivo individuales
function Move-DirectoryContent {
    param (
        [string]$Source,
        [string]$Destination
    )
    if (-not (Test-Path $Destination)) {
        New-Item -ItemType Directory -Path $Destination -Force | Out-Null
    }
    
    $items = Get-ChildItem -Path $Source
    foreach ($item in $items) {
        $target = Join-Path $Destination $item.Name
        if ($item.PSIsContainer) {
            Move-DirectoryContent -Source $item.FullName -Destination $target
        } else {
            if (Test-Path $target) {
                [System.IO.File]::Delete($target)
            }
            [System.IO.File]::Move($item.FullName, $target)
        }
    }
    [System.IO.Directory]::Delete($Source, $true)
}

# Mueve un directorio completo resolviendo colisiones de forma segura
function Move-DirectorySafely {
    param (
        [string]$SourceDir,
        [string]$DestParentDir
    )
    if (-not (Test-Path $DestParentDir)) {
        New-Item -ItemType Directory -Path $DestParentDir -Force | Out-Null
    }

    $folderName = [System.IO.Path]::GetFileName($SourceDir)
    $uniqueName = Get-UniqueDirectoryName -BaseDir $DestParentDir -PreferredName $folderName
    $targetPath = Join-Path $DestParentDir $uniqueName

    try {
        [System.IO.Directory]::Move($SourceDir, $targetPath)
    } catch {
        Move-DirectoryContent -Source $SourceDir -Destination $targetPath
    }

    return $targetPath
}

# Mueve un archivo a una carpeta de destino resolviendo colisiones de nombres
function Move-FileSafely {
    param (
        [string]$SourceFilePath,
        [string]$DestDirectoryPath
    )
    if (-not (Test-Path $DestDirectoryPath)) {
        New-Item -ItemType Directory -Path $DestDirectoryPath -Force | Out-Null
    }

    $fileName = [System.IO.Path]::GetFileName($SourceFilePath)
    $uniqueFileName = Get-UniqueFileName -BaseDir $DestDirectoryPath -PreferredFileName $fileName
    $destFilePath = Join-Path $DestDirectoryPath $uniqueFileName

    [System.IO.File]::Move($SourceFilePath, $destFilePath)
    return $destFilePath
}

# Ejecuta 7-Zip para listar los archivos contenidos en el comprimido
function Get-ArchiveItems {
    param (
        [string]$ArchivePath
    )
    $pinfo = New-Object System.Diagnostics.ProcessStartInfo
    $pinfo.FileName = $SevenZipPath
    $pinfo.Arguments = 'l -slt "{0}"' -f $ArchivePath
    $pinfo.RedirectStandardOutput = $true
    $pinfo.UseShellExecute = $false
    $pinfo.CreateNoWindow = $true

    $process = New-Object System.Diagnostics.Process
    $process.StartInfo = $pinfo
    $process.Start() | Out-Null
    $output = $process.StandardOutput.ReadToEnd()
    $process.WaitForExit()

    if ($process.ExitCode -ne 0) {
        throw "7-Zip devolvio codigo de error $($process.ExitCode) al leer el archivo '$ArchivePath'."
    }

    $lines = $output -split "`r?`n"
    $items = @()
    $currentItem = $null
    $inList = $false

    foreach ($line in $lines) {
        $trimmed = $line.Trim()
        if ($trimmed -eq "----------") {
            $inList = $true
            continue
        }

        if (-not $inList) { continue }

        if ($trimmed -like "Path =*") {
            if ($currentItem -ne $null -and $currentItem.Count -gt 0) {
                $items += $currentItem
            }
            $currentItem = @{}
        }

        if ($currentItem -ne $null -and $trimmed -match '^([^=]+)\s*=\s*(.*)$') {
            $key = $Matches[1].Trim()
            $val = $Matches[2].Trim()
            $currentItem[$key] = $val
        }
    }
    if ($currentItem -ne $null -and $currentItem.Count -gt 0) {
        $items += $currentItem
    }

    return $items
}

# Analiza la estructura de archivos dentro del comprimido
function Get-ArchiveRootStructure {
    param (
        $Items
    )
    if ($Items.Count -eq 0) {
        return $null
    }

    $rootNames = @()
    foreach ($item in $Items) {
        $path = $item["Path"]
        if ([string]::IsNullOrEmpty($path)) { continue }

        $normalizedPath = $path.Replace("\", "/")
        $parts = $normalizedPath.Split("/")
        $rootNames += $parts[0]
    }

    $uniqueRoots = @($rootNames | Select-Object -Unique)
    if ($uniqueRoots.Count -ne 1) {
        return $null
    }

    $singleRoot = $uniqueRoots[0]

    $isFolder = $false
    foreach ($item in $Items) {
        $path = $item["Path"]
        if ([string]::IsNullOrEmpty($path)) { continue }
        $normalizedPath = $path.Replace("\", "/")

        if ($normalizedPath -eq $singleRoot -and $item["Folder"] -eq "+") {
            $isFolder = $true
            break
        }
        if ($normalizedPath.StartsWith($singleRoot + "/")) {
            $isFolder = $true
            break
        }
    }

    if ($isFolder) {
        return $singleRoot
    }
    return $null
}

# Planificación jerárquica y evaluación de unwrap (Caso A, B, C, D)
function Plan-DirectoryHierarchy {
    param (
        [string]$CurrentSourceDir,
        [string]$SourceRootDir,
        [string]$DestRootDir,
        [string]$CurrentRelativePath,
        [System.Collections.Generic.List[PSObject]]$ArchivesToExtract,
        [System.Collections.Generic.List[PSObject]]$FilesToCopy
    )

    $currentDirInfo = [System.IO.DirectoryInfo]::new($CurrentSourceDir)
    if ($currentDirInfo.Name -eq "_done" -or $currentDirInfo.Name -eq "done" -or $currentDirInfo.Name.StartsWith("_temp_extract_")) {
        return
    }

    $subDirs = @(Get-ChildItem -Path $CurrentSourceDir -Directory | Where-Object { $_.Name -ne "_done" -and $_.Name -ne "done" -and -not $_.Name.StartsWith("_temp_extract_") })
    $allFiles = @(Get-ChildItem -Path $CurrentSourceDir -File)

    $primaryArchives = @()
    $secondaryArchives = @()
    $regularFiles = @()

    foreach ($file in $allFiles) {
        $ext = $file.Extension.ToLower()
        $isFirstVolume = $file.Name -match '\.7z\.001$'
        if (($archiveExtensions -contains $ext -or $isFirstVolume) -and -not (Is-SecondaryPart $file)) {
            $primaryArchives += $file
        } elseif (Is-SecondaryPart $file) {
            $secondaryArchives += $file
        } else {
            $regularFiles += $file
        }
    }

    $isRoot = [string]::Equals([System.IO.Path]::GetFullPath($CurrentSourceDir), [System.IO.Path]::GetFullPath($SourceRootDir), [System.StringComparison]::OrdinalIgnoreCase)

    # Caso A: Unwrap de subdirectorio único si no tiene ficheros propios
    if (-not $isRoot -and $primaryArchives.Count -eq 0 -and $secondaryArchives.Count -eq 0 -and $regularFiles.Count -eq 0 -and $subDirs.Count -eq 1) {
        $singleChild = $subDirs[0]
        $childName = $singleChild.Name
        $parentOfCurrent = [System.IO.Path]::GetDirectoryName($CurrentRelativePath)
        $newRelative = if ([string]::IsNullOrEmpty($parentOfCurrent)) { $childName } else { [System.IO.Path]::Combine($parentOfCurrent, $childName) }

        Plan-DirectoryHierarchy -CurrentSourceDir $singleChild.FullName -SourceRootDir $SourceRootDir -DestRootDir $DestRootDir -CurrentRelativePath $newRelative -ArchivesToExtract $ArchivesToExtract -FilesToCopy $FilesToCopy
        return
    }

    $currentTargetDir = if ([string]::IsNullOrEmpty($CurrentRelativePath)) { $DestRootDir } else { [System.IO.Path]::Combine($DestRootDir, $CurrentRelativePath) }

    foreach ($regFile in $regularFiles) {
        $FilesToCopy.Add([PSCustomObject]@{
            SourceFile = $regFile.FullName
            TargetDir = $currentTargetDir
        })
    }

    foreach ($arc in $primaryArchives) {
        $ArchivesToExtract.Add([PSCustomObject]@{
            Archive = $arc
            TargetExtractDir = $currentTargetDir
        })
    }

    foreach ($sub in $subDirs) {
        $subRelative = if ([string]::IsNullOrEmpty($CurrentRelativePath)) { $sub.Name } else { [System.IO.Path]::Combine($CurrentRelativePath, $sub.Name) }
        Plan-DirectoryHierarchy -CurrentSourceDir $sub.FullName -SourceRootDir $SourceRootDir -DestRootDir $DestRootDir -CurrentRelativePath $subRelative -ArchivesToExtract $ArchivesToExtract -FilesToCopy $FilesToCopy
    }
}

# --- VALIDACION DE PARAMETROS ---

if ([string]::IsNullOrEmpty($DestDir)) {
    $DestDir = Read-Host "Por favor, introduce la ruta del directorio de destino"
}

if ([string]::IsNullOrEmpty($DestDir)) {
    Write-Error "El directorio de destino no puede estar vacio."
    exit 1
}

# Asegurar rutas absolutas
$SourceDir = [System.IO.Path]::GetFullPath($SourceDir)
$DestDir = [System.IO.Path]::GetFullPath($DestDir)

if (-not (Test-Path $SourceDir -PathType Container)) {
    Write-Error "El directorio de origen '$SourceDir' no existe o no es una carpeta."
    exit 1
}

if (-not (Test-Path $DestDir)) {
    Write-Host "Creando el directorio de destino: $DestDir" -ForegroundColor Cyan
    New-Item -ItemType Directory -Path $DestDir -Force | Out-Null
}

$rootDoneDir = Join-Path $SourceDir "_done"

Write-Host "=============================================" -ForegroundColor Green
Write-Host "  INICIANDO DESCOMPRESION JERARQUICA TRANSACCIONAL" -ForegroundColor Green
Write-Host "  Origen:      $SourceDir" -ForegroundColor White
Write-Host "  Destino:     $DestDir" -ForegroundColor White
Write-Host "  Carpeta Fin: $rootDoneDir" -ForegroundColor White
Write-Host "=============================================" -ForegroundColor Green

$archiveExtensions = @(".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".iso", ".xz")

# 1. Planificar Unidades de Trabajo de primer nivel
$workUnits = [System.Collections.Generic.List[PSObject]]::new()

# Subdirectorios de primer nivel
$firstLevelDirs = Get-ChildItem -Path $SourceDir -Directory | Where-Object { $_.Name -ne "_done" -and $_.Name -ne "done" -and -not $_.Name.StartsWith("_temp_extract_") }
foreach ($dir in $firstLevelDirs) {
    $unitArchives = [System.Collections.Generic.List[PSObject]]::new()
    $unitFiles = [System.Collections.Generic.List[PSObject]]::new()

    Plan-DirectoryHierarchy -CurrentSourceDir $dir.FullName -SourceRootDir $SourceDir -DestRootDir $DestDir -CurrentRelativePath $dir.Name -ArchivesToExtract $unitArchives -FilesToCopy $unitFiles

    if ($unitArchives.Count -gt 0 -or $unitFiles.Count -gt 0) {
        $workUnits.Add([PSCustomObject]@{
            Type = "RootDirectory"
            RootSourcePath = $dir.FullName
            Name = $dir.Name
            Archives = $unitArchives
            FilesToCopy = $unitFiles
            RootArchiveParts = @()
        })
    }
}

# Archivos comprimidos sueltos en el primer nivel
$firstLevelFiles = Get-ChildItem -Path $SourceDir -File
foreach ($file in $firstLevelFiles) {
    $ext = $file.Extension.ToLower()
    $isFirstVolume = $file.Name -match '\.7z\.001$'
    if (($archiveExtensions -contains $ext -or $isFirstVolume) -and -not (Is-SecondaryPart $file)) {
        $parts = Get-ArchiveParts $file
        $unitArchives = [System.Collections.Generic.List[PSObject]]::new()
        $unitArchives.Add([PSCustomObject]@{
            Archive = $file
            TargetExtractDir = $DestDir
        })

        $workUnits.Add([PSCustomObject]@{
            Type = "RootArchive"
            RootSourcePath = $file.FullName
            Name = $file.Name
            Archives = $unitArchives
            FilesToCopy = [System.Collections.Generic.List[PSObject]]::new()
            RootArchiveParts = $parts
        })
    }
}

if ($workUnits.Count -eq 0) {
    Write-Host "No se encontraron archivos comprimidos ni carpetas para procesar." -ForegroundColor Yellow
    exit 0
}

Write-Host "Se encontraron $($workUnits.Count) unidad(es) de trabajo a procesar.`n" -ForegroundColor Cyan

# 2. Procesamiento por Unidad de Trabajo
foreach ($unit in $workUnits) {
    Write-Host "`n--- [UNIDAD DE TRABAJO] $($unit.Name) ($($unit.Type)) ---" -ForegroundColor Yellow
    $unitSuccess = $true

    # A. Copiar ficheros no comprimidos de esta unidad
    if ($unit.FilesToCopy.Count -gt 0) {
        Write-Host "  Preservando $($unit.FilesToCopy.Count) archivo(s) no comprimido(s)..." -ForegroundColor Cyan
        foreach ($item in $unit.FilesToCopy) {
            $targetDir = $item.TargetDir
            if (-not (Test-Path $targetDir)) {
                New-Item -ItemType Directory -Path $targetDir -Force | Out-Null
            }
            $targetFile = Join-Path $targetDir ([System.IO.Path]::GetFileName($item.SourceFile))
            try {
                Copy-Item -Path $item.SourceFile -Destination $targetFile -Force
                Write-Host "    [COPIADO] '$([System.IO.Path]::GetFileName($item.SourceFile))' -> '$targetDir'" -ForegroundColor Gray
            } catch {
                $unitSuccess = $false
                Write-Host "    [ERROR COPIA] '$([System.IO.Path]::GetFileName($item.SourceFile))': $_" -ForegroundColor Red
            }
        }
    }

    # B. Extraer comprimidos de esta unidad
    foreach ($entry in $unit.Archives) {
        $archive = $entry.Archive
        $targetBaseDir = $entry.TargetExtractDir
        Write-Host "  Extrayendo: $($archive.Name) -> Destino: $targetBaseDir" -ForegroundColor Cyan
        
        $parts = Get-ArchiveParts $archive

        try {
            $items = Get-ArchiveItems $archive.FullName
        } catch {
            Write-Host "    [ERROR] No se pudo leer el archivo: $_" -ForegroundColor Red
            $unitSuccess = $false
            continue
        }

        $totalUncompressedBytes = 0
        foreach ($item in $items) {
            if ($item.ContainsKey("Size") -and $item["Folder"] -ne "+") {
                $itemSize = 0
                if ([long]::TryParse($item["Size"], [ref]$itemSize)) {
                    $totalUncompressedBytes += $itemSize
                }
            }
        }

        $requiredSpaceBytes = $totalUncompressedBytes + ([long]$BufferMB * 1024 * 1024)
        $freeSpaceBytes = Get-FreeSpace $targetBaseDir

        if ($freeSpaceBytes -lt $requiredSpaceBytes) {
            Write-Host "    [CRITICO] Espacio en disco insuficiente en el destino." -ForegroundColor Red
            $unitSuccess = $false
            break
        }

        $cleanBaseName = Get-CleanArchiveBaseName $archive
        $singleRootFolder = Get-ArchiveRootStructure $items
        
        $tempDirName = "_temp_extract_$([guid]::NewGuid().Guid)"
        $tempExtractDir = Join-Path $targetBaseDir $tempDirName
        New-Item -ItemType Directory -Path $tempExtractDir -Force | Out-Null

        $candidates = @($null)
        if ($PasswordList -ne $null -and $PasswordList.Count -gt 0) {
            $candidates += $PasswordList
        }

        $successfulPassword = $null
        $extractionSuccess = $false
        $duration = 0

        foreach ($pwd in $candidates) {
            if (Test-Path $tempExtractDir) {
                [System.IO.Directory]::Delete($tempExtractDir, $true)
            }
            New-Item -ItemType Directory -Path $tempExtractDir -Force | Out-Null

            $pinfo = New-Object System.Diagnostics.ProcessStartInfo
            $pinfo.FileName = $SevenZipPath
            if ($pwd -ne $null) {
                $escapedPwd = $pwd.Replace('"', '\"')
                $pinfo.Arguments = 'x "{0}" -o"{1}" -p"{2}" -y' -f $archive.FullName, $tempExtractDir, $escapedPwd
            } else {
                $pinfo.Arguments = 'x "{0}" -o"{1}" -y' -f $archive.FullName, $tempExtractDir
            }
            $pinfo.RedirectStandardOutput = $true
            $pinfo.UseShellExecute = $false
            $pinfo.CreateNoWindow = $true

            $process = New-Object System.Diagnostics.Process
            $process.StartInfo = $pinfo
            
            $startTime = Get-Date
            $process.Start() | Out-Null
            $process.WaitForExit()
            $endTime = Get-Date

            if ($process.ExitCode -eq 0) {
                $successfulPassword = $pwd
                $extractionSuccess = $true
                $duration = [Math]::Round(($endTime - $startTime).TotalSeconds, 2)
                break
            }
        }
        
        if ($extractionSuccess) {
            Write-Host "    [EXITO] Extraccion completada en $duration seg." -ForegroundColor Green

            if (-not (Test-Path $targetBaseDir)) {
                New-Item -ItemType Directory -Path $targetBaseDir -Force | Out-Null
            }
            
            if ($singleRootFolder -ne $null) {
                $cleanRoot = $singleRootFolder.Trim('/', '\', ' ')
                $extractedSourceDir = Join-Path $tempExtractDir $cleanRoot
                
                if (Test-Path $extractedSourceDir) {
                    $uniqueName = Get-UniqueDirectoryName -BaseDir $targetBaseDir -PreferredName $cleanRoot
                    $finalDestDir = Join-Path $targetBaseDir $uniqueName
                    
                    if ($uniqueName -ne $cleanRoot) {
                        Write-Host "    [RENOMBRADO] La carpeta '$cleanRoot' ya existe. Renombrando a '$uniqueName'." -ForegroundColor Yellow
                    }
                    
                    Move-DirectoryContent -Source $extractedSourceDir -Destination $finalDestDir
                    [System.IO.Directory]::Delete($tempExtractDir, $true)
                } else {
                    $cleanBase = $cleanBaseName.Trim('/', '\', ' ')
                    $uniqueName = Get-UniqueDirectoryName -BaseDir $targetBaseDir -PreferredName $cleanBase
                    $finalDestDir = Join-Path $targetBaseDir $uniqueName
                    
                    if ($uniqueName -ne $cleanBase) {
                        Write-Host "    [RENOMBRADO] La carpeta '$cleanBase' ya existe. Renombrando a '$uniqueName'." -ForegroundColor Yellow
                    }
                    
                    Move-DirectoryContent -Source $tempExtractDir -Destination $finalDestDir
                }
            } else {
                $cleanBase = $cleanBaseName.Trim('/', '\', ' ')
                $uniqueName = Get-UniqueDirectoryName -BaseDir $targetBaseDir -PreferredName $cleanBase
                $finalDestDir = Join-Path $targetBaseDir $uniqueName
                
                if ($uniqueName -ne $cleanBase) {
                    Write-Host "    [RENOMBRADO] La carpeta '$cleanBase' ya existe. Renombrando a '$uniqueName'." -ForegroundColor Yellow
                }
                
                Move-DirectoryContent -Source $tempExtractDir -Destination $finalDestDir
            }
        } else {
            $unitSuccess = $false
            Write-Host "    [ERROR] La extraccion de '$($archive.Name)' fallo." -ForegroundColor Red
            if (Test-Path $tempExtractDir) {
                [System.IO.Directory]::Delete($tempExtractDir, $true)
            }
        }
    }

    # C. Transacción de Finalización (Movimiento a _done)
    if ($unitSuccess) {
        if (-not (Test-Path $rootDoneDir)) {
            New-Item -ItemType Directory -Path $rootDoneDir -Force | Out-Null
        }

        if ($unit.Type -eq "RootArchive") {
            foreach ($part in $unit.RootArchiveParts) {
                if (Test-Path $part.FullName) {
                    $movedPath = Move-FileSafely -SourceFilePath $part.FullName -DestDirectoryPath $rootDoneDir
                    Write-Host "  [FINALIZADO] '$($part.Name)' movido a '_done/'." -ForegroundColor DarkGray
                }
            }
        } elseif ($unit.Type -eq "RootDirectory") {
            if (Test-Path $unit.RootSourcePath) {
                $movedDir = Move-DirectorySafely -SourceDir $unit.RootSourcePath -DestParentDir $rootDoneDir
                Write-Host "  [FINALIZADO] Carpeta '$($unit.Name)' movida integramente a '_done/'." -ForegroundColor Green
            }
        }
    } else {
        Write-Host "  [TRANSACCION CANCELADA] No se movera '$($unit.Name)' a '_done/' debido a errores. El contenido original permanece intacto." -ForegroundColor Yellow
    }
}

Write-Host "`n=============================================" -ForegroundColor Green
Write-Host "  PROCESO COMPLETADO CON EXITO" -ForegroundColor Green
Write-Host "=============================================" -ForegroundColor Green
