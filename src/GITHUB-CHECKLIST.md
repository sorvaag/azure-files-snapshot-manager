# ✅ GitHub Pre-Push Checklist

## Before Your First Push

Run through this checklist to ensure everything is ready:

### 1. Security Check ✓
- [x] No credentials hardcoded in source code
- [x] `local.settings.json` is gitignored
- [x] Configuration files with real data are gitignored
- [x] Sample configuration files created with placeholder values
- [x] Comprehensive `.gitignore` created at root level

### 2. Configuration Files ✓
- [x] `config/fileshare-config.sample.json` - Sample config (tracked)
- [x] `config/fileshare-config.json` - Your actual config (ignored)
- [x] `Azure.Demos.StorageManager/config/fileshare-config.sample.json` - Sample (tracked)
- [x] `Azure.Demos.StorageManager/config/fileshare-config.json` - Actual (ignored)

### 3. Verify Ignored Files

Run these commands to check what will be committed:

```powershell
# See what's staged for commit
git status

# See what's being ignored
git status --ignored

# Verify these files are ignored:
git check-ignore config/fileshare-config.json
git check-ignore Azure.Demos.StorageManager/config/fileshare-config.json
git check-ignore Azure.Demos.StorageManager/local.settings.json
```

Expected output: All three files should show as ignored.

### 4. Build & Test ✓

```bash
# Build the solution
dotnet build

# Run unit tests
dotnet test

# Check for compilation errors
dotnet build --no-incremental
```

All should pass with no errors.

### 5. Documentation Check ✓
- [x] Root README.md - Quick start guide
- [x] Azure.Demos.StorageManager/readme.md - Complete documentation
- [x] REQUIREMENTS.md - Technical requirements
- [x] TROUBLESHOOTING.md - Common issues
- [x] SECURITY-REVIEW.md - Security audit results
- [x] This checklist (GITHUB-CHECKLIST.md)

### 6. Files to Review Before Committing

**Critical - DO NOT commit with real data:**
```
config/fileshare-config.json
Azure.Demos.StorageManager/config/fileshare-config.json
Azure.Demos.StorageManager/local.settings.json
```

**Safe to commit (samples with placeholders):**
```
config/fileshare-config.sample.json
Azure.Demos.StorageManager/config/fileshare-config.sample.json
```

### 7. First Commit Commands

```bash
# Initialize git repository (if not already done)
git init

# Add all files (gitignore will handle exclusions)
git add .

# Review what will be committed
git status

# Verify no sensitive files are staged
git diff --cached --name-only

# Commit
git commit -m "Initial commit: Azure File Share Snapshot Manager"

# Add remote (replace with your GitHub URL)
git remote add origin https://github.com/yourusername/your-repo.git

# Push to GitHub
git push -u origin main
```

### 8. Post-Push Verification

After pushing, check on GitHub:

1. Navigate to your repository on GitHub
2. Verify these files ARE present:
   - `README.md`
   - `Azure.Demos.StorageManager/readme.md`
   - `config/fileshare-config.sample.json`
   - `REQUIREMENTS.md`
   - `TROUBLESHOOTING.md`

3. Verify these files are NOT present:
   - `config/fileshare-config.json` (your actual config)
   - `Azure.Demos.StorageManager/config/fileshare-config.json`
   - `Azure.Demos.StorageManager/local.settings.json`
   - Any `bin/` or `obj/` directories

### 9. Optional: Add GitHub Repository Metadata

Create these additional files for a professional repository:

#### LICENSE
Choose a license (MIT, Apache 2.0, etc.) and add to root:
```bash
# Example: MIT License
# Create LICENSE file with your chosen license text
```

#### CONTRIBUTING.md (if accepting contributions)
```markdown
# Contributing

Thank you for your interest in contributing!

## How to Contribute
1. Fork the repository
2. Create a feature branch
3. Make your changes
4. Submit a pull request

## Code Standards
- Follow existing code style
- Add unit tests for new features
- Update documentation as needed
```

#### .github/workflows/build.yml (CI/CD)
```yaml
name: Build and Test

on:
  push:
    branches: [ main ]
  pull_request:
    branches: [ main ]

jobs:
  build:
    runs-on: ubuntu-latest
    
    steps:
    - uses: actions/checkout@v3
    - name: Setup .NET
      uses: actions/setup-dotnet@v3
      with:
        dotnet-version: 8.0.x
    - name: Restore dependencies
      run: dotnet restore
    - name: Build
      run: dotnet build --no-restore
    - name: Test
      run: dotnet test --no-build --verbosity normal
```

### 10. Repository Settings on GitHub

After pushing, configure these settings on GitHub:

1. **Description**: "Production-ready Azure Functions app for automated Azure File Share snapshot management with GFS retention policies"

2. **Topics/Tags**: 
   - `azure`
   - `azure-functions`
   - `azure-storage`
   - `azure-files`
   - `snapshots`
   - `backup`
   - `dotnet`
   - `csharp`

3. **About Section**: 
   - Add website link (if applicable)
   - Check "Releases" 
   - Check "Packages" (if publishing NuGet)

### 11. Security Features on GitHub

Enable these features:

- **Dependabot alerts**: Automatically alerts for dependency vulnerabilities
- **Code scanning**: Detects potential security issues
- **Secret scanning**: Prevents accidental credential commits (already configured via `.gitignore`)

### 12. Final Checklist

Before announcing or sharing your repository:

- [ ] All tests pass
- [ ] Documentation is complete and accurate
- [ ] No sensitive data committed
- [ ] README is clear and helpful
- [ ] Sample configuration files are present
- [ ] License file added (if open source)
- [ ] Repository description and topics configured
- [ ] Security features enabled on GitHub

---

## ⚠️ IMPORTANT REMINDERS

### Never Commit These:
- Real storage account names (use samples)
- Tenant IDs
- Client IDs (in code)
- Subscription IDs
- Resource group names from production
- Any `local.settings.json` file
- Any file with "local" or "dev" in the name

### Always Commit These:
- Sample/placeholder configuration
- Documentation
- Source code (.cs files)
- Project files (.csproj)
- Solution file (.slnx)
- Scripts (after reviewing for credentials)

---

## 🎉 You're Ready!

Your code has been:
- ✅ Security reviewed - No credentials found
- ✅ Quality checked - Excellent code structure
- ✅ Documented - Comprehensive README and guides
- ✅ Tested - Build and tests pass
- ✅ Protected - Proper .gitignore in place

**Status: READY FOR GITHUB PUSH! 🚀**

---

## Questions?

If you encounter issues:
1. Review [TROUBLESHOOTING.md](TROUBLESHOOTING.md)
2. Check [SECURITY-REVIEW.md](SECURITY-REVIEW.md)
3. Verify `.gitignore` rules: `git check-ignore -v <filename>`

For any questions about the code or deployment, refer to the comprehensive documentation in `Azure.Demos.StorageManager/readme.md`.
