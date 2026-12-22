# Evolution

A planet where life evolves by itself, and you watch.

## Watch a planet

Needs the .NET 10 SDK, nothing else.

```bash
dotnet run -c Release --project src/Evolution.Web
```

Then open http://localhost:5290. Stop it with Ctrl+C.

- **Speed**: buttons or keys 1 to 5; space pauses. A year is 60 steps: one minute at 1×, 1.5 seconds at 40×.
  Most lives last a few years.
- **Map**: drag to move, scroll or pinch to zoom. A white ring shows which creature a click would
  choose. Following one slows time to 1× until you close it.
- **Bodies show genes**: fur, legs, fins, neck, armour, horns, teeth and eye size all come from the genes.
  Colour only tells species apart.
- **New planet**: every number from 1 to 999,999 is a different world. The same number replays the same history.
  Life starts with 10 creatures in one spot of the largest sea, at 1×.

Time stands still while no page is open. Nothing is saved yet: stopping the program ends the planet.

By default only this computer can open the page. To allow other devices on your home network (there is no
password, so anyone on it can control the planet), add `-- --urls http://0.0.0.0:5290` to the command.

## Does evolution get interesting? Result of 22 December 2026: yes

Before the viewer, a prototype without graphics had to pass a check on many planets.

**18 of 24 new planets pass every check; at least 12 were needed.** These planets were never used for
tuning. The full report is in `results/final.html`.

- All 24 kept at least 3 species, had bodies matching their climate, and had meat eaters throughout.
- Four failed because their species were too similar in size. Two hit the 40,000-creature safety cap,
  so they don't count as passes.
- Match between body and climate: 0.81 on average. For genes that do nothing: 0.08. With climate
  switched off (14 planets, shorter runs): 0.01.
- One tuning round was used, out of the two allowed. It made diet and body size worth evolving.

That check started each planet with 300 creatures spread over 60 places. Life now starts with 10 in one
place, which looks more natural. On the same 24 planets, **13 pass** with the new start (12 needed): 4 hit
the creature cap, 4 lack a size range or meat eaters, and 3 have too few species. Results vary a lot by chance, so
the drop from 18 may or may not be real. On 200 other planets, life
never died out at the start.

Known weak spots:

- The smallest species always sits at the minimum body size, so tiny creatures are still favoured.
- Some planets grow far too many creatures.
- Speed on a Raspberry Pi has not been measured.

To repeat the check with the current start (about 4 minutes on 14 threads):

```bash
dotnet run -c Release --project src/Evolution.Lab -- 101 24 results/check.json
```

## Tests and batch runs

```bash
dotnet test -c Release
```

```bash
dotnet run -c Release --project src/Evolution.Lab -- 1 14 results/trial.json --ticks=8000
```

The arguments are: first seed, number of planets, output file. With an output file it also writes an
HTML report next to it. `--ticks=N` stops early for a quick look (those planets show as "Unfinished"),
`--founders=N` changes how many creatures life starts with, and `--no-climate` switches off the effect of temperature as a control experiment.

## How it works

- **Planet** (`Planet.cs`): a map that wraps east-west, with terrain, water, rain, seasons and slow
  ice-age cycles. It grows grass, leaves and algae. Everything comes from one seed.
- **Creatures** (`Gene.cs`, `World.cs`): 17 working genes, such as size, insulation, diet, armour and
  senses, each with a cost. Two more genes do nothing and show what pure chance looks like.
- **No fitness score**: creatures eat, hunt, breed and die. Energy only enters through plants.
- **Species** (`SpeciesTracker.cs`): found by looking for real gaps between groups of genomes. This only
  names what happened; it never affects a creature.
- **Pass check** (`Observer.cs`, `Gate`): the rule for continuing the project.

| Project | Role |
|---|---|
| `src/Evolution.Core` | The simulation. No dependencies |
| `src/Evolution.Web` | Runs one live planet and shows it in the browser, over a WebSocket. Plain JavaScript, no build step |
| `src/Evolution.Lab` | Runs many planets in parallel and writes the report |
| `tests/Evolution.Tests` | Same seed gives same history, energy is never created, species splitting, the pass check, messages to the page |

## The pass rule

A planet passes when all of these hold:

1. From generation 200 to 1,200, at least 3 species of 25+ creatures exist in 95% of samples.
2. The temperature creatures' bodies suit follows where they live (correlation of at least 0.4, and at
   least 0.2 above the genes that do nothing).
3. From generation 700, in 90% of samples there is a meat-eating or omnivorous species, and the largest
   species is at least 3 times heavier than the smallest.

The project continues if at least half of the planets pass. Rules 1 and 2 were fixed before the first
run. Rule 3 was added after it, because planets were passing with nothing but tiny plant eaters.
