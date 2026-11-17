AttentiveClass 1.4.0 source

Build prerequisites: .NET SDK 8 and an installed copy of Worst Class Ever 1.0.2.
The project references the game's Managed assemblies without redistributing them.

Build from this directory:
dotnet build AttentiveClass.csproj -c Release -p:GameDir="D:\steam\steamapps\common\Worst Class Ever"

Run pure rule and dictionary checks from this directory:
dotnet run --project Tests/Tests.csproj -c Release -- ../Package/vocabulary.json ../Package/poetry.json

Rebuild the dictionary from an ECDICT CSV downloaded separately:
python Tools/prepare_vocabulary.py path/to/ecdict.csv ../Package/vocabulary.json --audit vocabulary-audit.json
Preserve ECDICT-LICENSE.txt when redistributing the generated dictionary.

Poetry preparation requires opencc-python-reimplemented:
python Tools/prepare_poetry.py
The script downloads Chinese Poetry's Tang and Song collections and retains its MIT license.

The pure tests do not open the game and do not establish cross-machine multiplayer compatibility.
