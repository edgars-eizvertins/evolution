# Evolution

A self-running simulation of life evolving on a planet. The user watches in the browser and will later be
able to influence it. See `README.md` for usage, results and the pass rule.

## Commands

```bash
dotnet run -c Release --project src/Evolution.Web        # viewer at http://localhost:5290
dotnet test -c Release                                   # all tests, a few seconds
dotnet test -c Release --filter SpeciesTests             # one test class
dotnet run -c Release --project src/Evolution.Lab -- 101 24 results/check.json   # full check, about 4 minutes
dotnet run -c Release --project src/Evolution.Lab -- 1 14 --ticks=8000           # quick look, about 30 seconds
```

Always use Release: the simulation is much slower in Debug. Node.js is not needed or used.

## Layout

- `src/Evolution.Core`: the simulation, no dependencies. `World.cs` has the creature rules (move, eat, hunt,
  live, breed) and the `Rules` settings; `Gene.cs` the genes and formulas; `Planet.cs` the map, climate and
  plants; `SpeciesTracker.cs` finds species; `Observer.cs` holds the pass check (`Gate`).
- `src/Evolution.Web`: runs one live planet. `PlanetHost.cs` owns the world, `Messages.cs` defines what is
  sent, `wwwroot/` is the page (plain JavaScript modules and Canvas, no build step).
- `src/Evolution.Lab`: runs many planets in parallel and writes a report.

## Rules to keep

- **No fitness score.** Never reward or steer creatures. Success only comes from eating, surviving and breeding.
- **Species are only labels.** Nothing in the simulation may depend on a creature's species.
- **Energy enters only through plants** (and the founders). A test checks this.
- **The same planet number gives the same history.** All randomness goes through `Rng`; no `Random`, clock
  time or unordered iteration in `Evolution.Core`. Watching must not change history.
- **Every advantage has a cost.** A gene without a trade-off just runs to its maximum.
- **`NeutralA` and `NeutralB` must stay without effect.** They show what pure chance looks like.
- **One planet at a time** in the viewer. Running many planets is only for the Lab.
- Only the `PlanetHost` thread may touch the world. Everything else goes through its command queue.

## Things that must match

- The order of `enum Gene` and the `G` table in `wwwroot/creature.js`. New working genes go before
  `NeutralA`, and `Genes.Count` and `Genes.Functional` must be updated.
- The binary messages in `Messages.cs` and `onBinary` in `wwwroot/app.js`.
- `PlanetHost.Speeds` and the `data-speed` buttons in `index.html`, including the keyboard keys in `app.js`.
- Creatures stay sorted by id; the page relies on it to follow them between frames.

## When changing the simulation

- Any rule change gives every planet a different history, so old results no longer apply.
- Run the full check on planets 101 to 124 and compare with the README. 13 of 24 pass now and 12 are needed,
  so there is little room. Results vary by chance: a difference of a few planets may mean nothing.
- Don't tune the rules against planets 101 to 124. Use planets 1 to 24 for that.
- Update the numbers in the README when they change.

## Good to know

- Nothing is saved yet. Restarting the viewer ends the planet the user is watching, so note its number and
  year first and tell them.
- Only one copy of the viewer can use port 5290.
- Time stands still while no page is open.
- `results/` is ignored by git, except `final.html`.
