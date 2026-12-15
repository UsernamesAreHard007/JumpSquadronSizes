# Jump Squadron Sizes (AuroraPatch mod)

**Targets Aurora C# 3.3.1.** (Source port of the original 2.7.1 Jump Squadron Sizes mod, updated to handle 3.3.1's obfuscated type layout.)

Adds two smaller, cheaper maximum jump-squadron size technologies that unlock automatically alongside the vanilla size-3 technology:

| Technology Name | Max Ships in Squadron | Engine Cost Multiplier | Unlock Condition |
|---|---|---|---|
| **Max Jump Squadron Size - 2 (Cost x 0.9)** | `2` (jump ship + 1) | `0.9x` | Granted automatically with **Max Jump Squadron Size - 3** (ID `819`) |
| **Max Jump Squadron Size - 1 (Cost x 0.8)** | `1` (jump ship alone) | `0.8x` | Granted automatically with **Max Jump Squadron Size - 3** (ID `819`) |

Neither technology clutters your research queue (`AutomaticResearch = 1`): once an empire researches or starts with **Max Jump Squadron Size - 3**, both smaller sizes immediately appear in the Jump Engine design window's squadron-size drop-down (including for empires that already had size 3 researched before installing the mod).

> [!CAUTION]
> **Do not report bugs on a modded save file.** Never submit bug reports to the Aurora developer using a save file created or played with this (or any other) mod installed.

## What problem it solves

In vanilla Aurora, jump drive squadron sizes start at **3 ships** (`Cost x 1.0`) and scale upward (`4`, `5`, `6`, etc.) at increasing cost. If you are designing a solo scout, survey ship, or two-ship hunter-killer pair that will never jump a larger squadron, you are forced to pay full `1.0x` squadron cost for unused transit capacity. This mod adds size `2` (`0.9x` cost) and size `1` (`0.8x` cost) options for smaller jump-capable hulls.

## Install

1. Ensure **AuroraPatch** is already installed in your Aurora folder (providing `AuroraPatch.exe` and `0Harmony.dll`).
2. Download the release `.zip` and extract it into `<Aurora>\Patches\` so that `JumpSquadronSizes.dll` sits inside `<Aurora>\Patches\JumpSquadronSizes\`.
3. Launch Aurora via `AuroraPatch.exe` and check the AuroraPatch log for:
   ```text
   [JumpSquadronSizes] Hooked shared technology loader: ...
   [JumpSquadronSizes] Database updated: ...


## Building from source

If you prefer to compile the mod yourself:

1. Ensure the **.NET Framework 4.8 targeting pack** and **.NET SDK** are installed.
2. Clone or download this repository, open a terminal in the project folder, and run:
   ```powershell
   dotnet build -c Release -p:AuroraRoot="C:\Path\To\Aurora"