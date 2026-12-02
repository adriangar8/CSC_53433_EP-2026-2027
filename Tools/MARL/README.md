# MARL: training the red army (MA-POCA)

Design and reasons: [Docs/Kingdoms/MARL.md](../../Docs/Kingdoms/MARL.md). Code: `Assets/Student/MARL` (MarlBrain,
SoldierAgent). Scene: `Assets/Student/Scenes/KingdomsMARL.unity` (Tools ▸ Kingdoms ▸ Build MARL Scene): red learns, blue
evolves with the neural brain, so no model servers are needed.

## Once per machine: the Python trainer

ML-Agents Release 23: Unity package `com.unity.ml-agents` 4.0.0 (already in Packages/manifest.json), Python package
`mlagents` 1.1.0, which needs Python 3.10.1 to 3.10.12.

With conda:

```
conda create -n kingdoms-marl python=3.10.12 -y   # mlagents 1.1.0 needs Python 3.10.1 to 3.10.12
conda activate kingdoms-marl
pip install mlagents==1.1.0 "setuptools<70"   # mlagents 1.1.0 still imports pkg_resources, removed from newer setuptools
mlagents-learn --help                         # check
```

Or with uv, inside the repo:

```
cd Tools/MARL
uv venv --python 3.10 .venv
source .venv/bin/activate          # Windows: .venv\Scripts\activate
uv pip install mlagents==1.1.0 "setuptools<70"
```

`.venv/` and `results/` are git-ignored.

## Train in the Editor (quick check)

1. Open `KingdomsMARL.unity`. Set the World's run speed to the fastest.
2. From the repo root, with the environment active (`conda activate kingdoms-marl`):
   `mlagents-learn Tools/MARL/kingdoms_poca.yaml --run-id=red-poca-01 --results-dir=Tools/MARL/results`
3. When it prints "Start training by pressing the Play button", press Play.
4. Curves: `tensorboard --logdir Tools/MARL/results` (Environment/Group Cumulative Reward goes up when red learns).
5. Stop with Ctrl+C in the terminal: the policy is saved as `Tools/MARL/results/red-poca-01/RedArmy.onnx`.

Resume: same command with `--resume`. Without a trainer, Play still works: red then acts at random.

## Use the trained policy

Copy `RedArmy.onnx` into `Assets/Student/MARL/Models/`, make an inactive GameObject with a Behavior Parameters component
whose Model is that file and Behavior Type is Inference Only, and drag it into the MARL brain's Agent Template
(`Lab1 World/Brains/MARL`). Every red soldier then uses the trained policy.

## Long runs (room machines, at night)

Build a Linux player of KingdomsMARL (File ▸ Build Profiles, Linux, scene KingdomsMARL only), copy it to the machine, then
`mlagents-learn Tools/MARL/kingdoms_poca.yaml --run-id=red-poca-02 --env=<build>/Kingdoms.x86_64 --num-envs=4 --no-graphics`.
DSI rules: 18h-8h and weekends.

## Keep for the defense

TensorBoard curves (group reward, episode length), the `.onnx`, and a video of trained red against blue.
