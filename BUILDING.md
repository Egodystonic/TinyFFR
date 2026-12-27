# Building TinyFFR

## Windows

* Install .NET 10 and .NET 11, then run `dotnet workload install wasm-tools` in an elevated terminal
* Install latest Visual Studio (2026 or newer, older versions can't load the .NET 11 projects), ensure the **.NET Desktop Development** and **Desktop Development with C++** workloads are installed
* Install [CMake](https://cmake.org/)
* Open command prompt in `/ThirdParty/` folder
	* Run `dotnet run build_and_copy_all_third_party.cs`; takes 1.5 to 2 hours the first time, around an hour of which is the web build (add `-- desktop` to skip it)
* Open command prompt in `/TinyFFR.Native/build/` folder
	* Run `dotnet run build.cs` -- this builds TinyFFR.Native and can be repeated whenever you make changes
* Open `TinyFFR.slnx`, make sure `x64` configuration is selected, build all

## MacOS

* Install .NET 10 and .NET 11, then run `dotnet workload install wasm-tools` (with `sudo` if .NET is installed system-wide)
* Install IDE(s) of your choice, Rider + CLion recommended
* Install [CMake](https://cmake.org/) and [Ninja](https://ninja-build.org/)
	* Via homebrew: `brew install cmake ninja`
* Install xcode-select (if XCode itself is not already installed) (`xcode-select --install`)
* Open terminal in `/ThirdParty/` folder
	* Run `dotnet run build_and_copy_all_third_party.cs`; takes 30mins to an hour for desktop, plus the web build (add `-- desktop` to skip it)
* Open terminal in `/TinyFFR.Native/build/` folder
	* Run `dotnet run build.cs` -- this builds TinyFFR.Native and can be repeated whenever you make changes
* Build solution/C# projects with `dotnet` or your IDE

## Linux

* Install .NET 10 and .NET 11, then run `dotnet workload install wasm-tools` (with `sudo` if .NET is installed system-wide)
* Install IDE(s) of your choice, Rider + CLion recommended
* Install required dependencies (alter the following commands if necessary according to your pre-existing environment):
	* `sudo apt-get update`
    * `sudo apt-get install -y cmake build-essential python3 libglu1-mesa-dev ninja-build libc++-dev libc++abi-dev clang mesa-common-dev libxi-dev libxxf86vm-dev libgl1-mesa-dev libgles2-mesa-dev libegl1-mesa-dev libwayland-dev libxkbcommon-dev wayland-protocols`
* Open terminal in `/ThirdParty/` folder
	* Run `dotnet run build_and_copy_all_third_party.cs`; takes 30mins to an hour for desktop, plus the web build (add `-- desktop` to skip it)
* Open terminal in `/TinyFFR.Native/build/` folder
	* Run `dotnet run build.cs` -- this builds TinyFFR.Native and can be repeated whenever you make changes
* Build solution/C# projects with `dotnet` or your IDE

## Build Script Arguments

With no arguments, the two scripts build all the native libraries used by the repository, in both `Debug` and `Release`. Add one or more of the following to build only part of it (e.g. `dotnet run build_and_copy_all_third_party.cs -- web filament release`):

* `desktop` or `web`: Only build for that platform. If you don't need the web integration, use `desktop`; the `wasm-tools` workload is then not required
* `debug` or `release`: Only build that configuration. The web projects always use the `Release` native libraries
* `assimp`, `filament` or `sdl`: Only build that dependency (third party script only)
* `build` or `copy`: Only execute that step (third party script only)

On Windows, use a command prompt or PowerShell rather than Git Bash; Filament refuses to build there.

## Web

The build scripts above create everything the web integration (**/Integrations/TinyFFR.Web/**) needs:

* **/ThirdParty/build_output/web/Release/lib/** containing the `.a` files
* **/ThirdParty/build_output/web/emdawnwebgpu/** containing the `library_*.js` files

If you'd rather not build them yourself, you can run the `create_nuget_packages.yml` GitHub workflow and extract its `native_libs_web` artifact in to **/ThirdParty/build_output/web/** instead.

### 1: Run the web test project

* Open terminal in `/Testing/Integrations/TinyFFR.Tests.Integrations.Web/` folder
	* Run `dotnet run`
* Open the printed `App url` in a browser that supports WebGPU
	* If you publish and host the page yourself instead, serve it from `localhost` or over HTTPS; WebGPU is unavailable otherwise

### 2: Build the web NuGet package

* Build **/Publishing/TinyFFR.NuGet/** and **/Integrations/TinyFFR.Web/** in `Release` mode
* Open terminal in `/Publishing/TinyFFR.Web.NuGet/` folder
	* Run `dotnet build -c Release`
* The final .nupkg is placed in the **build_output** folder. To test it, see **/Testing/NupkgTesting/** below

# Repository Structure

## /

The root folder contains the `Directory.Build.props` file which sets some universal constants used by every project in the solution.

## /TinyFFR/

This folder contains the primary C# library source.

## /TinyFFR.Native/

This folder contains the first-party native (C++) code bundled alongside the C# library.

## /ThirdParty/

This folder contains some third-party dependencies that TinyFFR relies on; each constituent folder is integrated as a [git subtree](https://www.atlassian.com/git/tutorials/git-subtree).

See above for build instructions.

## /Integrations/

This folder contains projects dedicated to providing integrations of TinyFFR with various third-party libraries/platforms.

## /Testing/

This folder contains various projects dedicated to testing TinyFFR.

### /Testing/Benchmarks/

This folder contains the performance benchmarks, built on BenchmarkDotNet. Each benchmark lives in its own folder within the **TinyFFR.Benchmarks** project (**Smoke**, a broad sweep over as much of the library as possible, and **Soak**, a long-running steady-state render loop that deliberately runs outside BenchmarkDotNet so that no garbage collection is ever forced), and the **Harness** folder holds the shared infrastructure they all use — factory/render-target lifetime, GPU resource reclamation, command-line parsing, and the visual-inspection run mode.

See **/Testing/Benchmarks/README.md** for how to run them and what the output means.

### /Testing/LocalDevTesting/

This folder contains the _LocalDevTesting_ C# project. This project is designed for impromptu/ad-hoc testing of the library while developing it. 

* The **TestSetup** folder contains some scaffolding that sets up common test functionality.
* The **TestMain.cs** file is where you should write any test code you want to write (and has some instructions on usage).

### /Testing/ManualIntegrationTestRunner/

This folder contains a small project designed to run integration tests from **TinyFFR.Tests**. Because Cocoa on MacOS enforces that only the main thread can interact with UI attempting to run these tests from the test project directly tends to fail.

### /Testing/NupkgTesting/

This folder contains projects specifically for verifying/testing a correct + complete NuGet .nupkg build just before publishing.

Each project looks for NuGet packages in the usual sources (e.g. nuget.org) as well as in the **local_packages** folder.

Additionally, the C# project imports the files from **/Testing/TestCommon/** as a reference under the virtual folder `TestCommonRef`. These are imported as file references rather than a project reference as the `TestCommon` project itself references the primary TinyFFR project (and the whole purpose of `NupkgTesting` is to import TinyFFR via NuGet package instead). Any edits to these files from within this project will change the files in **/Testing/TestCommon/** (and therefore alter the common test functions for all test projects).

**TinyFFR.Tests.Nupkg.Web** is the exception: it doesn't import those files, because they load assets and native libraries from disk and it runs in a browser. It can't be restored until a `TinyFFR.Web` package is available from one of the sources above.

### /Testing/test_assets/

This folder contains some rendering assets (textures, models, etc.) that are used by all tests.

### /Testing/TestCommon/

This project defines some common functionality used by all tests (e.g. location of test assets, setup of native dependency resolution).

### /Testing/TinyFFR.Tests/

This folder contains all of the unit and integration tests for TinyFFR.

### /Testing/Integrations/

These folders contain specialized test projects for testing integrations with third-party libraries/platforms.

**TinyFFR.Tests.Integrations.Web** runs in a browser and needs some extra setup; see the Web section above.

## /Documentation/

This folder contains the source for [the online manual](https://tinyffr.dev). The documentation is built using [Material for MKDocs](https://squidfunk.github.io/mkdocs-material/).

* The **source** folder contains the markdown files that ultimately become the pages of the documentation online.
* The **includes** and **theme_overrides** folders include meta-files for building the site.
* The output static HTML/CSS/JS will be built in to **output**. 

## /Publishing/

This folder contains projects and source dedicated to publishing TinyFFR (e.g. creation of NuGet packages).

### /Publishing/TinyFFR.NuGet/

This project builds the [.nupkg that is distributed on nuget.org](https://www.nuget.org/packages/Egodystonic.TinyFFR/).

* The **prebuilt_binaries** folder expects native dependencies built for the three supported platforms:
	* Windows binaries should be placed in **prebuilt_binaries/win-x64/**
	* Linux binaries should be placed in **prebuilt_binaries/linux-x64/**
	* MacOS binaries should be placed in **prebuilt_binaries/osx-arm64/**
* The final .nupkg is placed in the **build_output** folder.

### /Publishing/TinyFFR.**.NuGet/

The other projects in the `Publishing` folder help publish integration packages (e.g. packages integrating TinyFFR with third-party libraries/platforms).

They expect their corresponding integration projects (e.g. the corresponding project in /Integrations/) to be built first (in `Release` mode).

They also expect `TinyFFR.NuGet` to be built first.

`TinyFFR.Web.NuGet` also expects the web native libraries to be in **/ThirdParty/build_output/web/**; see the Web section above.

## Updating Third-Party Dependencies

This is a little involved at the moment:

### One-Time Setup

There's a fork of each third party dependency, clone the one(s) you're interested somewhere separate from each other and TinyFFR:

`https://github.com/Egodystonic/sdl.git`
`https://github.com/Egodystonic/assimp.git`
`https://github.com/Egodystonic/filament.git`

On each of these forks there is a branch **tinyffr/main** which represents the state of the codebase currently in the main TinyFFR branch/repo.

For each fork I also add a "source" remote:

`git remote add source https://github.com/libsdl-org/SDL.git`
`git remote add source https://github.com/assimp/assimp.git`
`git remote add source https://github.com/google/filament.git`

### Updating to newer version of third-party dep

* Firstly, update "source" (`git fetch source`) and probably make sure you're on **tinyffr/main** (`git checkout tinyffr/main`)
* Next, merge the source tag/commit in to **tinyffr/main**: `git merge v1.2.3`
	* This may require some manual merge management if the TinyFFR fork of the repo has TinyFFR changes
* Copy everything from this repo **except the .git folder** to the appropriate **ThirdParty** folder in the TinyFFR repo
* Re-run the third party build from the **ThirdParty** folder. You can supply an argument to the script to specify which dependency needs rebuilding (e.g. `dotnet run build_and_copy_all_third_party.cs assimp`)
* Re-run the first party native build (rebuild TinyFFR.Native in Visual Studio on Windows or run `dotnet run build.cs` in **/TinyFFR.Native/build/**)
* (Contributors only) Confirm everything still works, push **tinyffr/main**

### Making changes to third-party source

Note: For the sake of an easier workflow, it might be better to make changes in the main TinyFFR repo's appropriate **/ThirdParty/** folder, rebuilding + testing in-place until satisfied, and then follow the steps below for the forked dependency repo:

* Probably make sure you're on **tinyffr/main** (`git checkout tinyffr/main`)
* Create new branch for the modifications (e.g. `git checkout -b tinyffr/feature/feature_name`)
* Make changes, commit etc
* (Contributors only) push branch to remote, keep it up to date as changes are made
* Switch back to **tinyffr/main** (`git checkout tinyffr/main`), and merge in the feature (`git merge tinyffr/feature/feature_name`)
* Copy everything from this repo **except the .git folder** to the appropriate **ThirdParty** folder in the TinyFFR repo
* Re-run the third party build from the **ThirdParty** folder. You can supply an argument to the script to specify which dependency needs rebuilding (e.g. `dotnet run build_and_copy_all_third_party.cs assimp`)
* Re-run the first party native build (rebuild TinyFFR.Native in Visual Studio on Windows or run `dotnet run build.cs` in **/TinyFFR.Native/build/**)
* (Contributors only) Confirm everything still works, push **tinyffr/main**
