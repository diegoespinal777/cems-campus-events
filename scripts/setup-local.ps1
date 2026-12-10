<#
  CEMS - first-time local setup (Windows, PowerShell).
  Run from the solution root:   .\scripts\setup-local.ps1
  - Stores the connection string and classroom seed accounts in USER SECRETS (not in Git).
  - Creates the first EF Core migration if the Migrations folder does not exist yet.
  - Applies the migrations to LocalDB.
#>
param(
    [string]$Connection = "Server=(localdb)\MSSQLLocalDB;Database=CemsDb;Trusted_Connection=True;TrustServerCertificate=True",
    [string]$AdminEmail = "admin@cems.test",
    [string]$OrganizerEmail = "organizer@cems.test",
    [string]$SecondOrganizerEmail = "organizer2@cems.test",
    [string]$ParticipantEmail = "student@cems.test"
)

$ErrorActionPreference = "Stop"
$project = "src\Cems"

Write-Host "Choose ONE password for the demo accounts (8+ chars, upper, lower, digit):" -ForegroundColor Cyan
$secure = Read-Host -AsSecureString
$password = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))

dotnet tool update --global dotnet-ef | Out-Null

dotnet user-secrets set "ConnectionStrings:DefaultConnection" $Connection --project $project
dotnet user-secrets set "SeedAccounts:Administrator:Email" $AdminEmail --project $project
dotnet user-secrets set "SeedAccounts:Administrator:Password" $password --project $project
dotnet user-secrets set "SeedAccounts:Organizer:Email" $OrganizerEmail --project $project
dotnet user-secrets set "SeedAccounts:Organizer:Password" $password --project $project
dotnet user-secrets set "SeedAccounts:SecondOrganizer:Email" $SecondOrganizerEmail --project $project
dotnet user-secrets set "SeedAccounts:SecondOrganizer:Password" $password --project $project
dotnet user-secrets set "SeedAccounts:Participant:Email" $ParticipantEmail --project $project
dotnet user-secrets set "SeedAccounts:Participant:Password" $password --project $project

if (-not (Test-Path "$project\Migrations")) {
    Write-Host "Creating the InitialCreate migration..." -ForegroundColor Cyan
    dotnet ef migrations add InitialCreate --project $project --startup-project $project --output-dir Migrations
}

dotnet ef database update --project $project --startup-project $project

Write-Host ""
Write-Host "Done. Run the app with:  dotnet run --project src\Cems" -ForegroundColor Green
Write-Host "Accounts: $AdminEmail / $OrganizerEmail / $SecondOrganizerEmail / $ParticipantEmail (same password)."
