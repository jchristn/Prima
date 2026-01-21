Param(
    [string]$BaseDir = ".\\sample\\Text\\EnglishBase",
    [string]$ParquetDirName = "parquet",
    [string]$PythonExe = "python",
    [switch]$Clean = $true
)

$ErrorActionPreference = "Stop"

$urls = @(
    "https://huggingface.co/datasets/Salesforce/wikitext/resolve/main/wikitext-103-raw-v1/train-00000-of-00002.parquet",
    "https://huggingface.co/datasets/Salesforce/wikitext/resolve/main/wikitext-103-raw-v1/train-00001-of-00002.parquet",
    "https://huggingface.co/datasets/sedthh/gutenberg_english/resolve/main/data/train-00000-of-00037-f5fce855b93d2d02.parquet",
    "https://huggingface.co/datasets/sedthh/gutenberg_english/resolve/main/data/train-00001-of-00037-9f227d74fc154ce9.parquet",
    "https://huggingface.co/datasets/sedthh/gutenberg_english/resolve/main/data/train-00002-of-00037-bea1b37be317e1da.parquet",
    "https://huggingface.co/datasets/sedthh/gutenberg_english/resolve/main/data/train-00003-of-00037-04e66b9f8137658b.parquet"
)

$parquetDir = Join-Path $BaseDir $ParquetDirName
New-Item -ItemType Directory -Path $BaseDir -Force | Out-Null
New-Item -ItemType Directory -Path $parquetDir -Force | Out-Null

$expectedParquet = $urls | ForEach-Object { Join-Path $parquetDir ([System.IO.Path]::GetFileName($_)) }
$expectedTxt = $urls | ForEach-Object {
    $name = [System.IO.Path]::GetFileName($_)
    Join-Path $BaseDir ([System.IO.Path]::ChangeExtension($name, ".txt"))
}

if ($Clean) {
    Write-Host "Cleaning managed files in $BaseDir and $parquetDir..."
    foreach ($path in $expectedParquet + $expectedTxt) {
        if (Test-Path $path) {
            Remove-Item -Force $path
        }
    }
}

Write-Host "Downloading Parquet files to $parquetDir..."
foreach ($url in $urls) {
    $fileName = [System.IO.Path]::GetFileName($url)
    $outPath = Join-Path $parquetDir $fileName
    if (Test-Path $outPath) {
        Write-Host "  Skipping existing: $fileName"
        continue
    }
    Write-Host "  Fetching: $fileName"
    & curl.exe -L -o $outPath $url
}

Write-Host "Converting Parquet to text..."
$parquetFiles = Get-ChildItem -Path $parquetDir -Filter "*.parquet" | Select-Object -ExpandProperty FullName
if ($parquetFiles.Count -eq 0) {
    throw "No Parquet files found in $parquetDir"
}

& $PythonExe ".\\scratch\\convert_parquet_to_txt.py" `
    $parquetFiles `
    --out-dir $BaseDir `
    --normalize-newlines

Write-Host "Done. Output in $BaseDir (Parquet kept in $parquetDir)"
