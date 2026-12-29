# Husbandry (content mod)

Hitching posts, breeding, training and capsules for the player's animals, and an animal trader in Mourn (`husbandry`). Code: `Husbandry/`; its
records are added at load (Data file). Built on **Animal Behaviors** (`animal.behaviors`, locked in `meitou.lock.json`), which owns the
supported animals, animal sexes, the Hitched job, pens and grazing ([its docs](https://github.com/Meitou-Modding-Ecosystem/AnimalBehaviors/blob/beta/docs/animal-behaviors.md)).
Other mods extend Husbandry with trainable skills: [depending-on-husbandry.md](depending-on-husbandry.md).
Needs Meitou 0.28.0 or later (`gameVersion`; code-mod API 9, for networked commands and snapshot extras, see Multiplayer); the engine
assemblies stamped 0.28.0.0 (`Directory.Build.rsp`). Uses the engine's mod jobs (`AddJobType`,
`AddJobOffer`; task types 4510 to 4515, 4520 to 4523), mod skills and status effects, `PopulationSystem.SpawnIntoPlayerSquad` with an age and `SpawnPlatoon` (engine docs/modding.md "Mod jobs",
"World hooks").
Source art for animals not yet in the mod: [animals/README.md](../animals/README.md).

## Setting up a ranch

1. Research **Animal Husbandry** (Core, level 1, no blueprint). It unlocks the **Hitching Post** (build menu, Husbandry).
2. Build a post and an **Animal Feeder** (vanilla, research Item Storage) inside the pen, and stock the feeder with food.
3. Select animals, right-click the post and choose **Hitch here** (Animal Behaviors' job). Each one lists the "Hitched" job on the post in its
   jobs list; the X unhitches it. A post holds at most 6 animals.
4. Keep the squad's **Feed Animals** option on: hitched animals walk to the feeder themselves when hungry (vanilla goal 243, food from storage in
   a town of the player's; the post creates a player town).

## Hitching Post

The post is marked as an Animal Behaviors hitching post holding **6** animals (`Sites.MarkHitch` in the data phase): the framework offers its
Hitched job there, keeps the animals in a pen round it (settings **Pen radius**, **Grazing**: Animal Behaviors' docs "Hitching") and turns a
seventh away with "This post is full (6 animals)" over it.

- **Animals button**: on a selected post of the player's, **Animals (n/6)** opens a window listing each animal hitched there: name, race, sex,
  age (Pup, Teen, Adult), hunger (well fed from 200, hungry from 100, starving below; out of 300 as the character panel shows it), what it is
  doing (getting food, resting or moving in the pen, out of the pen, down) and a paired female's hours to her next litter. Refreshed once a
  game second (`PostRoster`, `HitchingPostWindow`).
- **Look**: see "Own models" under Training.

## Breeding

- **Adults**: age 0.6 or more, the game's "Adult" label (below 0.4 "Pup", below 0.6 "Teen"); elders too.
- **Sex**: Animal Behaviors' (half and half from the portrait serial; its docs "Sexes"). An animal the Beastmaster sells keeps the sex it was
  sold as (written to the framework's set sexes).
- **Same kind**: same RACE. Pack Beast and Garru share Garru; Domesticated Bull and Pack / Wild Bull are different races. Only races that
  support breeding (Supported animals) breed: by default not robots (Iron and Security Spiders, the Cleanser).
- **Tries**: a hitched adult female and an adult male of her race hitched to the same post try whenever both stand in its pen (Animal
  Behaviors' **Pen radius**) and are off cooldown; hitched animals following their squad away from the post do not try; each female
  in turn takes the best-fed free male. A try puts both on a cooldown of **Days between tries** (default 3) game days. The cooldown is each
  animal's own and keeps running whatever it does (knocked out, carried, unhitched, at another post, fighting); only the try needs the post,
  and an animal down at that moment waits. The chance follows the hungrier of the two: hunger 2 or more (well fed) 50 %, 1 to 2 (hungry)
  25 %, below 1 (starving) 10 % (settings).
- **Birth**: at once, no pregnancy. The pup is the mother's record, aged 0.05, born 12 units from her in her squad (a player character),
  hitched to her post, and "<mother> has given birth to a pup at the hitching post." is posted. None while the faction is at its head cap.
  When the post already holds 6 animals the pup stays unhitched, "This post is full (6 animals)" floats over it and "<mother>'s pup could
  not be hitched: the post already holds 6 animals." is posted.
- **Play-tested** (Observed, Matthew's "Settlement Test" save, 2026-11-23): a garru pair hitched to one post bred; the post then held three
  hitched animals.

## The Beastmaster of Mourn

A Western Hive soldier drone, the **Hive Beastmaster**, stands in Mourn's bar and sells garru, crabs and bonedogs, a male and a female of each,
kept in a pen behind the bar, and every animal pack.

- **Where**: Mourn is TOWN `963-gamedata.base` (editor name "Capital"); its bar is the home of the barman's squad `Bar Mourn`
  (`95554-Mourn.mod`), else the town's first bar. The town's housing picks that building, so the mod finds it in the running world, once
  Mourn's zone is loaded and the bar's doors are registered. His spot is the bar's first general node. The bar's floor is its lowest door's
  height. The pen's centre is fixed in the bar's frame: 56 units along its facing and 154 to its left, the ground behind the bar where a beak
  thing stood in play (Observed, Matthew's save 2026-11-19: 45 and 123, 46 under the floor), pushed a quarter further out. When the ground
  within 30 units of it is not open, the spot is turned round the bar by up to 90 degrees or pushed up to 80 units further. Open ground is
  walkable with the highest walkable surface at most 15 units over the bar's floor. Mourn lies in a pit, its roofs about level with the
  terrain round it (Observed, 2026-11-19: roof at 1100, floor at 1033), so a test against the terrain let stock onto the roof. Pen radius 50.
- **Him**: CHARACTER `3-Husbandry.mod`, a copy of the game's Western Hive "Soldier Drone" (`42196-rebirth.mod`) in Masterwork (armour grade
  5) Crab Armour and Crab Trousers, a Hiver Chain Shirt and a Naginata of Cross make (its only model, Meitou, is the top grade; a soldier
  drone wears no hat or shoes), combat skills 80, strength 75. Squad `4-Husbandry.mod`: him alone, Western Hive, no AI package. The mod adds
  it with `PopulationSystem.SpawnPlatoon` behind the bar (tag `husbandry.beastmaster`, saved with the platoon), holds it
  (`HoldPlatoon`, off screen only) and walks him back to his spot with a move order (`World.GiveOrder`, which holds him against his squad's
  mind until he arrives; with no package he stands idle after) whenever he stands idle away from it; more than 150 units from it and out of a fight he is put straight back
  there (a failed walk can leave him across town). A killed
  Beastmaster is not replaced.
- **Taking him for a walk**: another mod may walk him away from the bar (Kenshi Races' Marlo does). While his platoon's `ModTags` holds
  `husbandry.away` under that mod's id, Husbandry neither walks nor puts him back; the mod walks him and takes the tag off when he is back. After
  3 game hours away Husbandry takes the tag off itself and he goes back. Not saved by Husbandry (the tag is saved with the platoon).
- **Talk**: his conversation (DIALOGUE `5-Husbandry.mod`) is a hiver's talk of breaking wild beasts for the Hive; **Show me your beasts.**
  runs DA 48 CHOOSE_ANIMALS_BUYING, the game's animal buying window, which lists the animals of his faction and town within 3000 units
  (his stock) and his squad's within 2304 (engine docs/game/animals.md "Buying animals"). Prices are the game's: 14000 x (age + 0.1). **Show me your packs.** runs DA 1 TRADE, his shop.
- **Packs**: his squad is a trader's (`is trader`, he and it) with one empty VENDOR_LIST (`19-Husbandry.mod`), `vendors fill total amount` 0
  and `vendors refresh time` 24, so the engine gives it a squad shop that fills with nothing and a purse of 3000 (the squad shop minimum). After
  each fill the mod adds one of every animal pack the stock lacks: every CONTAINER whose `races` names a race of an ANIMAL_CHARACTER (only such
  a list lets an animal wear an item, the engine's `RaceLimiter`), found in the merged data at his first check and logged, so other mods'
  packs are sold too. Prices are the game's. A day later the fill clears the stock (goods sold to him too) and the packs come back.
- **Stock**: six places, a female and a male each of Garru (`42201-rebirth.mod`), Crab (`56088-Newwworld.mod`) and Dog, the bonedog
  (`3979-gamedata.base`). Each is a held platoon of its own (`SpawnPlatoon` from its SQUAD_TEMPLATE, `20-Husbandry.mod` to `22-Husbandry.mod`: the animal
  alone, of his faction and home town, aged 0.8, adult; tagged `husbandry.stock.<place>`) on a ring 20 units round the pen's centre. Once its
  platoon has loaded, the animal is named "Garru (female)" and so on, its sex kept by the mod. An idle one more than 50 units from the centre walks back (a move order, as his); one
  inside strolls now and then; one standing more than 15 units over the bar's floor (on its roof or upper floor) is put back on its ring spot.
- **Buying**: the window makes the bought animals the player's (the game's recruit). At the next check (once a game second) the mod sees the
  animal has become the player's, puts it on the ground 40 units outside the bar's lowest door (along the door's normal, away from the bar; 25
  when that is not open ground; no path from the pen to the buyer is sure) and orders it to follow the player character of its own faction nearest
  the Beastmaster (the buyer, who stands talking to him; in a shared game never another clan's person). A player's animal bought from him (its sex is in his table) standing 15 to 150 units over
  the bar's floor within 300 units of the door, out of a fight, is put there too: stock sold from the roof by v0.2.1 could not walk down.
  Its place fills again 24 game hours later. A place whose animal is gone without being sold (it
  died, or the squad left the world and came back without it) fills at once. The window's "Gender:" line shows the mod's sex (a Harmony
  postfix on the engine's `CharacterTrading.OpenCharacterTrade`; the game reads the look's `sex female`, which no animal has).

## Training

Animals learn six skills, each a mod skill in the stats window (`husbandry.fetch`, `.guard`, `.hunt`, `.scout`, `.pack`, `.tieup`; labels
"Beast: ..."), 0 until trained. They and Animal Handling are listed together at the foot of the stats window's Thievery column
(`AnimalSkills.Column`), under their own "-Beasts-" heading where Meitou has skill groups (`ModSkill.Group`, set by reflection so older Meitou
still loads the mod). A skill is **unlocked at 10**; below that the animal refuses the work that needs it: it keeps the job and stands
idle on it, floating "Needs Fetch 10: train it at a Training Post" at each game hour mark (`AnimalWork.Refused`). The job stays so a mod that
hands jobs out, such as Fiefdom 0.5.0's town animals (its Work tab lists every animal job offer, the Training Post's **Train: <skill>** among
them), does not loop on the refusal. Skills train on the game's curve (`ModSkill.Gain`), are saved and hashed by the engine with the character.
The **Animal Husbandry** research also unlocks the three buildings: Training Post `30-Husbandry.mod` (a storage for 20 Raw Meat, functionality `41-`), Pet Station `31-` (no
function), Bone Pile `32-` (a Raw Meat machine, below). Each wears its own model when the deployed data has it, else a game building's (the stand-in):
Training Post on Training Dummy, else Prisoner Pole; Pet Station on Bedroll, else Prisoner Pole; Bone Pile on Wooden Barrel, else Storage:
General, else Prisoner Pole. Build cost always comes from the stand-in (`TrainingData`). Checked once a game second; a job on a building
that is gone or not the player's comes off.

Own models: `Husbandry/Structures/training-post.glb`, `pet-station.glb`, `bone-pile.glb`, each with a `.json` (`research` `none`, so only the
Husbandry building shows in the build menu). Play's structure import ([structures.md](structures.md)) turns each into a building, ids
900200-, 900100- and 900000-Husbandry.mod (`Structures/ids.json`), which the data phase copies the look of. Heights 2.64 m, 1.62 m and 1.08 m:
the art prompts' sizes (project file `husbandry-training/art-prompts.md`) times 1.2, as for the Bathhouse's pieces, the Pet Station by its
width. Textures are shrunk to 2048.

The Hitching Post's look is `Husbandry/Structures/hitching-post.glb` (building 900400-Husbandry.mod, 1.3 m, the model's own height), on the
Prisoner Pole's build cost. Its textures stay at 4096 (`textureSize` in `hitching-post.json`): the badger painted on the sign is baked in many
small pieces across the atlas, and 2048 blurs it. Concept art: `concept-art/post-*.png`.

Every structure's `.json` sets `placement` `both` (interior and exterior furniture): the game opens the player's nearby buildings in build mode
only for interior furniture, so without it nothing could be placed inside one (`StructurePlacementTests`).

- **Training Post**: right-click it with animals selected and choose **Train: <skill>** (job types 4510 to 4515, "Training <skill>"; skills
  of other mods offer their own). An animal whose race does not support training, or that a skill's race list leaves out, keeps the job
  and stands idle, floating "A <race> can't learn <skill>" at each game hour mark (Supported animals). A post takes **one animal**: the first
  sent keeps it while it trains there; another sent to it waits on the job, floating "This Training Post already has an animal" each game
  hour, and takes the post once the first leaves (`TrainingPost.Choose`; not saved,
  so after a load the first in slot order keeps it). Only an animal **working** the job is in training (Working, below): a released one gives
  up its place, pen, panel row and trainer until it is back on the job. Without a trainer the animal keeps to a pen round the post as a hitched one does (Animal
  Behaviors' Pen radius and Grazing); while one works the post it stops grazing and, when free of the player's orders, walks to its spot
  30 units in front of the post and 20 to its right (`Trainers.PupilSpot`). It learns only while it and its trainer both stand within
  **50 units (5 m)** of the post (`Trainers.LessonReach`, `Lesson.Ready`).
- **Trainers** (job 4523 "Training animals", **Train animals here** on the Training Post, people; `Trainers`): while an animal of the player's
  holds a training job on the post, the trainer walks to its spot 30 units in front of it and 20 to its left (`Trainers.TrainerSpot`, 4 m from
  the animal's) and works there once within 50 units of the post; one farther off does not teach (a job of the chooser, `IJobSource`; it
  stands down when no animal trains there). A post takes **one trainer**: while one walks to it or works it on the job, the chooser refuses the job
  to anyone else ("Another trainer works this post"). An animal without a trainer floats "Waiting for a trainer" each game hour.
  **Drill** (`TrainingDrills`): from the check at which a trainer and its animal pair up (both at the post), the two face each other
  (`CharacterHot.Yaw`, each serial step while each stands idle), and every 10 s the trainer plays the clip `husbandry_training_drill` (2.97 s)
  once as a mod combat move (COMBAT_TECHNIQUE `40-`, `ThrowData.DrillTechnique`), looping while both stay on the post. A trainer above **30 Animal Handling**
  (`TrainingDrills.AdvancedLevel`) plays `husbandry_training_advanced` (4.97 s, COMBAT_TECHNIQUE `42-`, `ThrowData.AdvancedTechnique`) instead:
  the cat lady's HusbandryTrainingAdvanced, copied the same way; the pair's drill restarts when its trainer passes 30. The clip is Meshy's Cartographer as Kenshi
  Races' library retargeted it, copied into Husbandry's own animation files (Data file); Husbandry does not depend on Kenshi Races. Not saved:
  after a load the drill starts again. The animal gains, per game hour, 0.2 from a trainer at **Animal Handling** 1 (mod skill
  `husbandry.handling`, people start at 1) rising in a line to 0.8 at 50 or more: about two game days, or half a day, from 0 to 10. The
  trainer gains 0.5 Animal Handling a game hour. On Meitou 0.31 or later, experience filters see the trainer’s gain as
  `Work` and the animal’s as `Other`. **Treats** (`Treats`): Raw Meat kept in the post's own storage (Raw Meat only, one stack of 20,
  `TrainingData.PostMeat`). At each game hour mark the trainer feeds one from it; once the post is empty it walks to the nearest finished
  storage of the player's within 3000 units (300 m) of the post that holds Raw Meat, takes as much as the post has room for (less what it already
  carries), walks back and puts it in the post, floating "Fetching Raw Meat for treats". With none near, it floats "No Raw Meat for treats
  nearby: training at half speed" and keeps training. While the post has no treat the animal learns at half rate; while the trainer is away it
  waits.
- **Fetch** (job 4520 "Fetching", offered on every storage building of the merged data as **Fetch for here**): an idle animal free of the
  player's orders carries the output of the player's finished machines within 3000 units of the storage that the storage takes, nearest machine
  first, into the storage. It carries in its pack only (a live animal's main grid takes nothing, engine `Inventory.Add` `mainShut`), so without a
  pack it stands idle on the job, floating "Needs a pack on to fetch" each game hour. At 80 units of a building's centre it is there; after three walks to one target that end short, that target is skipped
  for a game hour. +0.5 Fetch a load.
- **Guard** (job 4521 "Guarding", **Guard here** on the Pet Station): the animal keeps to a pen round the station and, while within 2000 units
  of it (200 m), has the status effect **Guarding home** (+30 melee attack and defence). It trains 0.2 a game hour there, 2 in a fight.
- **Hunt** (job 4522 "Hunting", **Hunt from here** on the Bone Pile): the animal rests in a pen round the pile, then runs to a walkable spot
  just past the edge of the player outpost the pile stands in: at most its radius plus 30 m, at least half that (`Hunting.Range`; an
  outpost's radius is its farthest building plus 20 m, at least 125 m, engine `TownRefit`; a pile in no outpost takes 125 m). It turns back
  on arrival or after 2 game hours, and drops raw meat (the game's ITEM named "Raw Meat"; one
  piece plus one per 25 Hunt) into the pile's output, on the ground by it what does not fit. It rests 8 game hours at Hunt 10, down to 2 at 100,
  so it is home at least every 12 game hours (`Hunting.CycleHours`). +2 Hunt a hunt.
  The pile has no storage of its own: it is a machine (BUILDING_FUNCTIONALITY `38-`, function 4 refinery, `production mult` 0 so it makes
  nothing by itself, `max operators` 0 so it is automatic) whose one output slot holds 20 Raw Meat (none when the game has no item named Raw
  Meat). Haulers and Fetch animals take from it as from any machine's output and never put anything in. Its output bar shows the furthest
  hunter's cycle: resting fills it to half, the run out to three quarters, the run back to nearly full.
- **Scout**: the engine lets any character sneak (the original never lets an animal: engine docs/game/animals.md); the mod turns sneaking off
  for an animal below Scout 10. A scout gets **Scout trained**, +3 stealth per 10 levels, and trains 0.3 a game hour while sneaking. It has no
  sneaking animation.
- **Pack**: **Pack trained**, +3 strength per 10 levels (more carry weight). Trains 0.3 a game hour while its pack holds anything.
- **Tie up**: a melee hit landed by an animal with Tie up 10 or more knocks the foe out (`MedicalState.KnockOut`) with chance 0.25 % per level
  (2.5 % at 10, 25 % at 100), for 0.02 x level + 0.45 seconds, at most 2. Hits are observed with `ICombatHitObserver` and the knock-downs applied
  in the next serial step. +0.05 Tie up a landed hit. Aiming at the legs and severing one need an engine hit hook (Husbandry #40, #41).
- **Mount training**: not built; it belongs with Meitou Transport's riding.

**Job tasks** (`AnimalJobs`, a job of the chooser, `IJobSource`): an idle animal up and out of a fight, holding a training, Fetch, Guard or
Hunt job on a finished building of the player's, stands on that job's task (an Idle task from its job list). The jobs' own walks are move
orders, which take over and hand back. On an engine whose HUD Goal line names a running mod job (upstream VlcekM/MeitouClient#1672, fork
MeitouClientSandbox#137), the animal reads the job's name, e.g. "Training Fetch" or "Hunting", instead of Aimless; the trainer reads "Training
animals" there too. A dependent's training type is that mod's claim, so its animals keep the old line.

**Working** (`AnimalWork.Working`): the training, Fetch, Guard and Hunt jobs are work round the base. An animal works one only while its jobs
switch is on and it stands on no other job of its list (a Bodyguard or Staying close, which run with the switch off, or a job higher in the
list). Otherwise it is released (`AnimalWork.Release`): no pen, lesson, trip or Guard bonus, a job task it still stood on ends, and so does the
job's last walk while that is its only order (a move of the player's is left alone); it is decided again at once and follows, bodyguards or
does the rest of its list. It takes the job up again once back on it.

**Hunger**: a hungry animal (stomach empty, hunger below 2 of 3, `AnimalWork.HungryBelow`; the game's 243 Getting food and 259 food on the
ground weigh from 2.5, engine `FeedSystem.HungryBelow`, but an animal that eats a little at a time hovers round 2.5 for hours, so the jobs give
way only lower; above it the food goals still win between the jobs' walks; `AnimalWork.Hungry`) with food to go to is sent nowhere by its job: it gets no lesson walk, no Fetch
trip and no new hunt, and a hunter out on a run turns back to the pile. Food to go to is a finished storage of the player's standing on its own
(the engine's animal food finder skips one inside another building) within 3000 units (300 m) of the animal, or of a hunter's pile, holding
item function 3 food or 15 raw food, such as a stocked Animal Feeder (`AnimalWork.FoodNear`). So no move order of a job outranks its food
goals, and with the squad's Feed Animals on it walks to the feeder and eats. With nothing to eat near it keeps working.

An animal standing still for a medic (its goal 62 Standing still, which first aid asks of a patient) is never sent anywhere by a job or
the Training Post (`AnimalWork.Free`), so it can be treated.

Trips (fetch walks, hunts) are not saved: after a load a hunter starts resting again.

## Beast Capsules

ITEM `33-Husbandry.mod` **Beast Capsule**, the empty capsule (500 cats, one inventory cell, `stackable` 5; a copy of the game's Fertiliser,
else Leather or Hemp, for its weight and other fields), and ITEM `39-` **Filled Beast Capsule** (`CapsuleData.Filled`: a copy of it with
`stackable` 1, no recipe, and the icon `husbandry-beastcapsule-filled.png`, the same picture with a bright red outline, made by
`tools/make-icons.py`). Its inventory icon is `Husbandry/items/icons/husbandry-beastcapsule.png` (`tools/make-icons.py` from
`concept-art/beastcapsule-inventory.png`; record `icon`, `auto icon image` false), which Play copies into the deployed mod (`PlayDeployAssets`).
Its look is its own model, `Husbandry/ItemModels/beast-capsule.glb` (`size` 0.33 m in each capsule's `.json`, three times a hand-sized capsule so one on the ground is easy to see; textures 1024): the import
makes mesh `husbandry_beast_capsule.mesh` and MATERIAL_SPECS_CLOTHING `950000-Husbandry.mod` (`ItemModels/ids.json`), and when the data has
that material the data phase sets the capsule's `mesh`, `ground mesh` and `material` to them (else it keeps the stand-in's look). The Beastmasters keep 5 Beast Capsules in their shops after each fill.
ITEMs `43-` **Blue Beast Capsule** and `44-` **Gold Beast Capsule** (`CapsuleData.Kinds`, `CapsuleKind`; each a copy of the Beast
Capsule with its own name, text and `husbandry capture chance`):

| Capsule | Fails | Crafted from (Capsule Bench, 4 h) | Research | Model (`ItemModels/`, block) | Icon |
| --- | --- | --- | --- | --- | --- |
| Blue | 20% (0.8) | 1 Iron Plates, 1 Electrical Components | `45-` Advanced Capture: level 2, 4 h, after Animal Husbandry, 4 Book + 1 Ancient Science Book | `blue-capsule.glb`, 1 | `husbandry-bluecapsule.png` |
| Gold | 5% (0.95) | 1 Steel Bars, 1 Electrical Components | `46-` Pre-Collapse Capture: level 3, 10 h, after Advanced Capture, 4 Book + 1 Engineering Research | `gold-capsule.glb`, 2 | `husbandry-goldcapsule.png` |

Ingredients and research books are found by name (`BenchData.KindIngredients`, `CaptureResearch`). When the game lacks an ingredient, that
capsule gets no recipe and the bench doesn't list it; a missing research book is left out of the cost. Neither stops the mod loading. Each wears its own model (mesh
`husbandry_<model>.mesh`, material `950000 + 100 × block`) when the data has its material, else the Beast Capsule's look. Their icons are the
Beast Capsule's art with the red lacquer above the iron band turned blue or gold (`tools/make-icons.py`, `RECOLOURED`). They sell for what the
game makes of their ingredients (no `profitability` of their own). Every empty capsule's description ends with its catch chance on a wild beast (`CapsuleData.ChanceLine`: 60%, 80%, 95%), shown in the craft list and the tooltip. Emptied filled capsules come back as plain Beast Capsules. A throw uses the
first empty capsule of any kind in the thrower's inventory.

**Capsule Bench** (BUILDING `36-`, BUILDING_FUNCTIONALITY `37-Husbandry.mod`, build menu category HUSBANDRY, unlocked by Animal Husbandry,
which also enables the capsule's craft with `enable item`: a bench lists in the Crafting tab, and makes, only research-enabled crafts) crafts
capsules: two Iron Plates and one Leather (`ingredients` 200 / 100), 4 game hours each (`production time`). The game prices a crafted item at its
ingredients' worth times 1 + `profitability`, ignoring `value`, so the data phase sets `profitability` from the ingredients' worth in the loaded
data to keep the capsule at 500 cats (`BenchData.AddRecipe`; 0.17 on the base game). Its functionality is the game's `medical crafting basic`
with only the three capsules listed and no Fabrics input; `use range` 10. Its look is `Husbandry/Structures/capsule-bench.glb` (1.2 m, textures 2048;
building `900300-Husbandry.mod`) with two use nodes 10.4 units out at local +Z (the toolboard is at -Z), 3 units either side of its middle (the
game reads use nodes as the operator's spot only with two or more); it keeps the Basic Medical Workbench's
build cost (3 Iron Plates) and power draw (5), and is that bench when the import has not run.

- **Catch**: right-click an empty capsule in a character's own inventory (engine item use) within 40 units of an animal that is one of the
  player's whose race supports summoning, or is knocked out (unconscious) and of a race that supports taming (Supported animals), not dead,
  carried, wearing a backpack (it floats "Take <name>'s backpack off first") or already out of a capsule (one capsule per beast: one out of its
  capsule floats "<name> already has a Beast Capsule"). The nearest
  goes in with what it carries (nothing drops: a beast without a backpack carries only what its body is made with, such as the leather its
  race drops when butchered, and a summon makes that again; `CapsuleSystem.GoIn`), one empty capsule of the stack is used up, a **Filled Beast Capsule** bound to it drops on the
  ground where it lay, to be picked up, and the character leaves the world at the slow world of the same tick (`CapsuleSystem.Settle`: an item
  use runs in the inputs phase, where `CharacterTable.Remove` throws); a recall does the same.
- **Failed captures**: a catch of a beast not the player's (by hand or thrown) fails at one minus the capsule item's float field
  `husbandry capture chance` (`CapsuleData.CaptureField`; the Beast Capsule's is 0.6, so it fails 40% of the time; rolled from the world seed,
  the beast and the tick, `CapsuleSystem.Escapes`). The player's own animals are always caught. On a failure the beast breaks free ("<name>
  broke free!"): its KO timer ends, its blood comes up to at least 1 and every part not crushed or cut off comes up to at least half its
  maximum health (flesh − stun + rig, stun first; a head of 400 at −80 comes back at 200; `CapsuleSystem.HealToHalf`); the capsule is used up all the same.
  Any mod's ITEM with that field is an empty capsule at its own chance (clamped to 0..1, `CapsuleData.Chances`, read at load): it catches,
  is thrown and fills like the Beast Capsule, and an emptied filled capsule comes back as a Beast Capsule.
- **Throw**: right-click a beast a capsule may catch (a knocked-out one, or one of the player's own as above) and choose **Throw Beast
  Capsule**: the first selected character holding an
  empty capsule walks to within 300 units (30 m) of it (a move order, renewed every 2 s), stops (a move order to where it stands) and plays
  the throw: the clip is 1.7 s, the hand lets go 0.9 s in and the capsule flies at 300 units a second (`CapsuleThrows.LandAt`). Each tick until
  the clip has ended and the capsule has landed the thrower is turned to face the beast (`CharacterHot.Yaw`). Before the landing, only the
  player's order (an order in hand that is not the throw's own walk, or in the throw a goal more than 5 units from where it stopped) or a hit on
  the thrower (`ICombatHitObserver`), on the walk or in the throw, interrupts it: it fails with "Throw interrupted" and the capsule is kept.
  Until the throw is over the thrower's jobs and goals weigh 0 (`CapsuleThrows.Desire`, a chooser desire filter), so First Aid or another job
  can't take it off the throw (#177). In flight a red streak runs from the hand (`CapsuleThrows.Hand`, in the
  thrower's frame) to the beast on an arc a fifth of the distance high (`CapsuleFlights`: one small puff of `Poison_Gas_White` tinted red a
  tick, from `AddFrame`; display only: the engine has no way for a mod to draw a flying item). On landing it catches as above (failed captures included). Where it lands a pink
  mist rises for 3 s (the same particle system tinted, drawn by `CapsuleUi` from the landings the system queues). The throw plays the clip
  `husbandry_capsule_throw` (a disabled COMBAT_TECHNIQUE, so no fight picks it, played as a mod combat move; `ThrowData`) from
  `items/animations/husbandry_anims_male.skeleton` / `_female.skeleton`, an ANIMATION_FILE the data phase links to every race on the human skeletons
  (`ThrowData.OnHumanSkeleton`): a `male mesh` under `data/character/meshes/` (humans, shek, hivers, skeletons, fishmen: male_skeleton /
  female_skeleton bodies; not the Hive Queen) or in any mod's `items/races/` (bodies fitted onto those skeletons, such as Kenshi Races'; read
  from the data, no dependency). Only races loaded before Husbandry get it: a mod adding races goes above Husbandry in the mod list. The log
  says how many races were linked.
  The clip is Meshy's Ball_throw retargeted onto both skeletons with the Motion Lab (Meitou-Modding-Ecosystem/PZAKenshiMotionLab,
  `rig --reference`, then `motionlab.kenshi_export`), cut to 0.5-2.2 s of the source, played in place and turned so the hand lets go straight
  ahead. A throw also ends with a line over the thrower when the beast gets up, is carried or leaves, the thrower is down or has no empty
  capsule left, or after 2 minutes. Throws in progress are not saved.
- **Summon and recall**: a filled capsule stays bound to its beast. Right-click it while the beast is inside: the beast comes out 15 units
  from the character as a new member of the character's squad (`SpawnIntoPlayerSquad` at its age), with its name, sex, stored stats (every
  stat with storage), every registered mod skill's level (any mod's), its traits and every mod's character tag (`CharacterTags`) and its health,
  and the capsule keeps its body's lasting id (`LastingIds`). Right-click it while the beast is out and within 300 units (30 m): the beast goes
  back in with all of that as it is now, so gains made while out are kept (nothing drops). Going in takes every tag off the old body
  (`StoredBeast.Take`), so no mod finds a body that is in a capsule; the summon puts them on the new body (`StoredBeast.Restore`). A mod that
  keeps its own data on an animal keeps it in a character tag, which travels with it. A beast that died (its body still
  lying there too) or is gone for good leaves the capsule unbound, and its next click turns it into an empty capsule. A capsule acts at most once a second
  (`CapsuleSystem.SettleTicks`, 30 ticks): a click before then, or any further click while paused, says "Wait a moment" and does nothing.
- **Health in the capsule**: a beast goes in (caught or recalled) with its health as it is (`StoredHealth`: blood, hunger, food in the
  stomach, the knock-out and each part's flesh, treated damage, stun, wear and stump or crushed limb, by part string id; wounds are not kept),
  and comes out with it, healed for its game time inside at four times the game's rate (`StoredHealth.HealRate`): `MedicalState.Recover` for
  4 × the hours (a tended body: every wound treated and healing, stun gone, blood back at the resting rate, the knock-out counting down, and it
  wakes once its vital parts and blood allow), so a beast recalled in a recovery coma comes out still down unless it has been in long enough.
  Hunger stands still inside. A beast that went in before 0.11.36 kept no health and comes out fully healed once.
- **Rest after going in**: a beast that went in (caught or recalled) can't come out again for 20 seconds of game time
  (`CapsuleSystem.RedeployTicks`, 600 ticks): a click before then says "<name> is resting in the capsule for <n> more seconds".
  No room in the squad or the faction: the beast stays in. The click acts at once, in the item use's serial step.
- **Tooltip**: a filled capsule's tooltip (`CapsuleTooltip`, engine item tooltip lines) shows what it contains (name and kind), sex and age
  (adult from 0.6), whether the beast is in or out, Str, Tough, Dex, Atk, Def and Ath, the mod skills trained to 1 or more and its traits.
- **Beast traits**: unique qualities beyond a race's stats (id and value). A living animal's traits are its character tag `husbandry.traits`
  (`BeastTraits.TagMod`: `id=value;id=value`, ids in ordinal order, values invariant round-trip floats), so any mod reads and changes them
  on any animal with `BeastTraits.Of`, `Get` and `Set` (serial phases), and they are saved with the character. In a capsule they are
  `StoredBeast.Traits`, saved with it and shown in its tooltip. `BeastTraits.Register(new BeastTrait(id, label, format))` names one for the
  tooltip (an id holds no `=` or `;`); an unregistered one shows by its id. Nothing in Husbandry gives traits yet (rare catches, breeding and
  specialised training will).
- A filled capsule's `ModTag` is `husbandry.capsule:<key>`; the beasts are kept by key in the sidecar. An older save's full capsule (the empty
  record with a key) still works, and becomes a Filled Beast Capsule at its first click. Debug row **Husbandry: capsules** lists them.

## Supported animals

Animal Behaviors keeps the list (its docs "Supported animals"; debug row **Animal Behaviors: supported animals**). Husbandry reads its flags:
Breeding (pairs breed at a Hitching Post), Training (it learns skills at the Training Post), Taming (a wild one, knocked out, can be caught in
a Beast Capsule) and Summoning (one of the player's own can go into a Beast Capsule and come out again). Mods register animals with Animal
Behaviors; trainable skills with Husbandry ([depending-on-husbandry.md](depending-on-husbandry.md)).

## Building panel

A selected Husbandry building shows bars under its Condition (engine `AddBuildingRows`; `BuildingStatus`, rebuilt each training check, once
a game second; at most 6 bars a building, the engine's cap; shown from the snapshot's view, see Multiplayer):

- **Training Post**: per training animal "<name>: <skill>", filled towards 10 ("7.3/10") then towards 100, tooltip its trainer or "Waiting
  for a trainer"; under it "Trainer <name>" with Animal Handling (out of 100).
- **Bone Pile**: per hunter "<name>: Resting / Out hunting / Coming back", its cycle as the output bar shows it, and its Hunt.
- **Pet Station**: each guard's Guard.
- **Hitching Post**: each hitched female's "next litter", filled as her cooldown runs (full when ready), hours left as the value.
- **Capsule Bench**: the current capsule's progress, and "Crafter <name>" with the bench's `stat used` while someone works it ("No one at
  the bench" otherwise).

## Multiplayer

In a shared game only the server runs the mod's systems, and every clan is a faction of its own (engine `PlayerRoster`).
- **Whose buildings**: an animal works (Fetch, Guard, Hunt, training), eats from a feeder and a trainer takes treats only at finished buildings
  of the animal's or trainer's own faction, one a human plays (`Played`: the host's or a clan's), never another clan's.
- **Capsules**: a player's animal is caught only by a character of its own faction (`CapsuleSystem.CatchableBy`); a wild knocked-out beast by
  anyone.
- **What the interface shows**: the system `husbandry view` (`ViewSource`, an `ISnapshotSource`) publishes `HusbandryView` with each snapshot:
  the building bars, the Hitching Post rosters, the catchable beasts with their owners, the capsules in the air, the landings of the last second
  (`CapsuleThrows.LandingTicks`) and the bound beasts for the tooltips. It crosses to joined players as `husbandry:view` (`HusbandryViewCodec`,
  `RegisterSnapshotExtra`); the interface reads it from the shown snapshot (`ViewFeed`) and never a system. The throw row shows for a beast the
  viewer's faction may throw at (`WorldSnapshot.Viewer`). Text built on the server (bars, roster) is in the host's language.
- **Commands**: Throw Beast Capsule is `husbandry:throw-capsule` (`Commands`, `RegisterCommand`); the server takes a joined player's only when
  every thrower is of the sender's faction (at most 256). The debug rows' commands are not registered and act only on the host.
- Settings that change the simulation take the host's values; the capsule switches are server-wide (see "Settings").

## Settings

Breeding, Days between tries (1 to 30), the three chances, and Beastmaster of Mourn (on by default).

Two capsule switches, both on by default and server-wide (`Network.ServerSettings`: the engine's `ModSettingsGroup.MakeServerWide`, Meitou
0.53.0, called by reflection; on an older game each player keeps their own and the server's values still rule the simulation):

- **Capsule crafting**: off, build mode refuses the Capsule Bench ("Beast Capsule crafting is turned off", `CapsuleCrafting.Rule`, a placement
  rule; the bench stays in the build menu, which a mod can't change at run time) and a bench already built has its craft queue emptied at each
  slow world (`CapsuleCrafting.Stop`). Capsules then come only from the Beastmasters' shops, for servers that want them rare.
- **Beast capture**: off, nothing is caught by hand or by a throw (`CapsuleSystem.CaptureOn`: no beast is catchable, so the Throw Beast Capsule
  row is gone; a throw under way ends), a beast that is out can't be called back into its capsule, the Beastmasters stock no new capsules
  (`PackStock.Top`) and the bench is refused and stopped as with crafting off (`HusbandrySettings.CraftsCapsules`). A beast already in a capsule
  can still be let out, so no animal is lost; it stays bound, so it can be called back once capture is on again. A refused click says "Beast
  capture is turned off".

## Debug rows (F10)

- **Husbandry: hitched animals**: each hitched animal's race, sex, age, hunger and cooldown left, then the latest tries (also in the log).
- **Husbandry: capsules**: each animal kept in a Beast Capsule.
- **Husbandry: training drills**: whether the basic and advanced drill clips loaded (the log says so at start too), then each trainer and animal pair
  and whether it is drilling or resting; a trainer whose race does not link Husbandry's animation file is marked "has no drill clip".
- **Husbandry: Beastmaster**: where his pen is, whether he is placed, and each stock place (in the pen, filling, or sold and back at an hour).
- **Husbandry: animal trader at settlement**: puts a Beastmaster with the same stock and shop as Mourn's at one of your settlements. Type the
  settlement's name in the row's field (any case), or its number in the list the row prints when the name is missing or shared (1 = the first
  founded); leave it empty when you have one settlement. His pen is the first patch of even, walkable ground on rings 100 to 300 units round the
  settlement's centre, he stands between it and the centre, and both appear while you are there. His platoons are homed at the town site nearest
  the settlement, which the buying window needs. One per settlement; he runs whatever the "Beastmaster of Mourn" setting says.
- **Husbandry: try breeding now**: every pair tries at the next check, cooldowns ignored.

## Save data

The sidecar holds each animal's breeding cooldown (portrait serial, game hour it ends; before 0.11.20 only paired females' next tries), the Beastmaster's six stock places (portrait serial, refill hour) and each
settlement Beastmaster (settlement number, name, its six places) and the beasts bound to Beast Capsules (next key; key, record, kind, age, name, sex,
stored stats, mod skill levels, traits, every other mod's character tag, its health, the lasting id of its body while out, and the ticks before
the save it went in and its capsule was last used, since a loaded world counts its ticks from 0 again), each Bone Pile hunter's leg (portrait
serial, resting, out or back, game hour it ends) and the game hour of the last training and work check, version 10 (version 9 and older have no
hunts, so their hunters start with a rest; a version 8 capsule's beast
is taken to have gone in as the save loaded; version 7 capsules have no health or times, version 6 no tags; version 4 and 5 capsules have no
kind, traits or tags and are all inside). Versions 1 to 4 also held the hitches (portrait serial, post id) and the set sexes (from version
2); loading one hands them to Animal Behaviors, which saves them from then on. A version 3 sidecar loads with no capsule animals, a version 2
with no settlement Beastmasters either, a version 1 with none of the last four. All of it is in the world's state hash. A stock platoon is
found again by its tag (`husbandry.stock.N` in Mourn, `husbandry.stock.outpost.T.N` at settlement T); a place whose animal is not found after
a load adopts its platoon's animal again.

## Data file

Record ids `<n>-Husbandry.mod`: 1 the research, 2 the post (a copy of vanilla Prisoner Pole, `18913-small_changes_otto.mod`, without its cage
function, category HUSBANDRY), 3 the Beastmaster, 4 his squad, 5 his conversation, 6 to 18 its lines and the DA 48 and DA 1 actions, 19 his
shop's vendor list, 20 to 22 his stock's squads (Garru, Crab, Dog), 30 to 32 the training buildings, 33 the Beast Capsule, 34 the throw's COMBAT_TECHNIQUE, 35 the ANIMATION_FILE of both clips (linked into the humanoid races' `animation files`; files `items/animations/husbandry_anims_male.skeleton` / `_female.skeleton`: the game's skeleton bones, then the throw clip, then the drill clip and the advanced drill clip copied byte for byte from Kenshi Races' library with their names changed), 36 the Capsule Bench, 37 its functionality, 38 the Bone Pile's functionality, 39 the Filled Beast Capsule, 40 the trainer's drill COMBAT_TECHNIQUE, 41 the Training Post's storage functionality (function 2, `limit inventory` Raw Meat, `stackable bonus mult` so one stack holds 20), 42 the skilled trainer's advanced drill COMBAT_TECHNIQUE. Every building (post, training buildings, bench) is in the build menu category
HUSBANDRY (`HusbandryData.Category`; the menu lists a category's name as written). The entry adds them
in the data phase (`IModDataPhase.EditData`, engine docs/modding.md "Data phase") from the merged game data as it loads (`HusbandryData.Build`),
so they follow the player's own game and mods and need no install at build time. The shipped `Husbandry.mod` is empty (release
`empty-data-mod: true`); a `Husbandry.mod` generated by an older version (0.6.0 and before) should be deleted from the mods folder, since Play
never replaces an existing one.

## What's new

Once a world runs, when the mod is newer than the version the player last saw, the shared What's new window (GutenStructure
docs/whats-new.md) lists each release since from `Husbandry/changes.json` (newest first). Its X, Esc or a click outside it closes it and keeps
the version in the hidden setting `SeenVersion`. Each player-facing version bump adds an entry at the top.

## Languages

The mod's text is in every language Kenshi ships (GutenStructure docs/translations.md): `Husbandry/Locale/<code>.json` holds one catalogue per
language, embedded in the assembly. `ModText.Register` gives it to the engine for the settings and other engine-drawn texts; other texts go
through `ModText.Get`/`Format` where the mod makes them. Records Husbandry adds (buildings, research, dialogue) are translated when the data
phase makes them. A new or changed text needs its line in all nine catalogues (the shared tests check).

