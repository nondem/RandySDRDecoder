# analyze-codebase.ps1
# Quick analysis script for LLM agents to understand the RandySDRDecoder codebase

param(
    [string]$Action = "summary",
    [string]$Path = "."
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot\..

Write-Host "`n========================================" -ForegroundColor Cyan
Write-Host "  RandySDRDecoder Codebase Analysis" -ForegroundColor Cyan
Write-Host "========================================`n" -ForegroundColor Cyan

switch ($Action) {
    "summary" {
        Write-Host "[1] PROJECT STRUCTURE" -ForegroundColor Yellow
        Write-Host "-------------------"
        $dirs = Get-ChildItem -Directory | Where-Object { $_.Name -notin @("bin","obj",".git",".github") }
        foreach ($dir in $dirs) {
            Write-Host "  [DIR] $($dir.Name)" -ForegroundColor Green
        }
        
        Write-Host "`n[2] C# SOURCE FILES" -ForegroundColor Yellow
        Write-Host "-------------------"
        $csFiles = Get-ChildItem -Recurse -Filter "*.cs" -File | 
            Where-Object { $_.FullName -notmatch "(bin|obj|\.git)" } |
            Sort-Object FullName
        
        foreach ($file in $csFiles) {
            $relativePath = $file.FullName.Substring((Get-Location).Path.Length + 1)
            Write-Host "  [CS]  $relativePath" -ForegroundColor Gray
        }
        
        Write-Host "`n[3] PROJECT FILES" -ForegroundColor Yellow
        Write-Host "-----------------"
        $projFiles = Get-ChildItem -Filter "*.csproj"
        foreach ($proj in $projFiles) {
            Write-Host "  [PROJ] $($proj.Name)" -ForegroundColor Cyan
        }
        
        Write-Host "`n[4] DOCUMENTATION" -ForegroundColor Yellow
        Write-Host "-----------------"
        $mdFiles = Get-ChildItem -Filter "*.md"
        foreach ($md in $mdFiles) {
            Write-Host "  [MD]  $($md.Name)" -ForegroundColor Magenta
        }
        
        Write-Host "`n[5] BUILD STATUS" -ForegroundColor Yellow
        Write-Host "---------------"
        $dotnetVersion = dotnet --version 2>&1
        Write-Host "  .NET SDK: $dotnetVersion" -ForegroundColor Green
        
        Write-Host "`nAnalysis complete!`n" -ForegroundColor Green
    }
    
    "files" {
        Write-Host "`n[ALL C# FILES]" -ForegroundColor Yellow
        Write-Host "-------------"
        $csFiles = Get-ChildItem -Recurse -Filter "*.cs" -File | 
            Where-Object { $_.FullName -notmatch "(bin|obj|\.git)" } |
            Sort-Object FullName
        
        foreach ($file in $csFiles) {
            $relativePath = $file.FullName.Substring((Get-Location).Path.Length + 1)
            Write-Host "$relativePath"
        }
    }
    
    "structure" {
        Write-Host "`n[DIRECTORY STRUCTURE]" -ForegroundColor Yellow
        Write-Host "--------------------"
        $dirs = Get-ChildItem -Recurse -Directory | 
            Where-Object { $_.FullName -notmatch "(bin|obj|\.git)" } |
            Sort-Object FullName
        
        foreach ($dir in $dirs) {
            $relativePath = $dir.FullName.Substring((Get-Location).Path.Length + 1)
            $depth = ($relativePath.Split('\')).Count
            $indent = "  " * $depth
            Write-Host "$indent[DIR] $($dir.Name)" -ForegroundColor Cyan
        }
        
        Write-Host "`n[FILES BY TYPE]" -ForegroundColor Yellow
        Write-Host "--------------"
        $files = Get-ChildItem -Recurse -File | 
            Where-Object { $_.FullName -notmatch "(bin|obj|\.git)" }
        $groups = $files | Group-Object { $_.Extension } | Sort-Object Count -Descending
        
        foreach ($group in $groups) {
            Write-Host "`n$($group.Name.ToUpper()): $($group.Count) files" -ForegroundColor Yellow
            $group.Group | Select-Object -First 10 | ForEach-Object {
                $relativePath = $_.FullName.Substring((Get-Location).Path.Length + 1)
                Write-Host "  $relativePath" -ForegroundColor Gray
            }
        }
    }
    
    "help" {
        Write-Host "`nUSAGE:" -ForegroundColor Yellow
        Write-Host "------"
        Write-Host "  .\analyze-codebase.ps1 [action]" -ForegroundColor White
        Write-Host ""
        Write-Host "ACTIONS:" -ForegroundColor Yellow
        Write-Host "  summary   - Show project overview (default)" -ForegroundColor White
        Write-Host "  files     - List all C# source files" -ForegroundColor White
        Write-Host "  structure - Show directory structure" -ForegroundColor White
        Write-Host "  help      - Show this help message" -ForegroundColor White
        Write-Host ""
        Write-Host "EXAMPLES:" -ForegroundColor Yellow
        Write-Host "  .\analyze-codebase.ps1" -ForegroundColor White
        Write-Host "  .\analyze-codebase.ps1 files" -ForegroundColor White
        Write-Host "  .\analyze-codebase.ps1 structure" -ForegroundColor White
    }
    
    default {
        Write-Host "Unknown action: $Action" -ForegroundColor Red
        Write-Host "Use '-Action help' for usage information.`n" -ForegroundColor Yellow
    }
}
