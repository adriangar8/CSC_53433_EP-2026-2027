# StudentLabs

Our Lab 2 and Lab 3 work (terrain brushes, object brushes, scenery tools).

Why not in Assets/Student: Assets/Student has its own assembly (Student.asmdef, needed by the teachers' EvoSim
tools and tests). Code in an assembly cannot use the lab scripts in Assets/02 - Scripts (Brush, InstanceBrush,
CustomTerrain), so brush code lives here, in a folder without an assembly file. Code here can still use our
EvoSim code in Assets/Student.

- Lab2 - Terrain Brushes/AncientRoad: Prakhar's ancient road brush (see its README.md)
- Lab2 - Terrain Brushes/CastleWall: Prakhar's fractal castle wall brush (see its README.md)
- KingdomScenery: Prakhar's builder for the Kingdoms_scaled_update scene (its terrain is in
  Assets/Student/Terrain, its other generated assets in Assets/Student/Scenery/Generated)

Everything else we added: Assets/Student (EvoSim: board, soldiers, MARL, evolution, scenes including Kingdoms.unity),
Docs/Kingdoms, Tools/Evolution, Tools/EvoSimServers, Tools/MARL, work_timeline.md.
