# Compare a decision tree, a random forest and a small neural network on the same land, then export the
# best of each task as plain C#.   python train_multi.py
import json, os, sys, numpy as np, warnings
from sklearn.tree import DecisionTreeRegressor
from sklearn.ensemble import RandomForestRegressor
from sklearn.neural_network import MLPRegressor
from sklearn.inspection import permutation_importance
from features_multi import NAMES

HERE = os.path.dirname(os.path.abspath(__file__))
CLASS = sys.argv[2] if len(sys.argv) > 2 else "VegetationModel"   # a second model gets its own name
OUT_CS = os.path.join(HERE, "..", "..", "Assets", "02 - Scripts", "06 - Learned Vegetation", CLASS + ".cs")
SPECIES = ["pine", "other_conifer", "broadleaf", "height"]

DATASET = os.path.join(HERE, sys.argv[1] if len(sys.argv) > 1 else "vegetation_dataset_multi.csv")
with open(DATASET) as fh:
    header = fh.readline().strip().split(",")
data = np.loadtxt(DATASET, delimiter=",", skiprows=1)
col = {n: data[:, i] for i, n in enumerate(header)}
X = np.column_stack([col[n] for n in NAMES])
# test on separate 64 x 64 blocks of land (same split as train.py): neighbouring cells are near-copies
block = (col["row"].astype(int) // 64) * 8 + col["col"].astype(int) // 64
blocks = np.unique(block)
test = np.isin(block, np.random.default_rng(0).choice(blocks, len(blocks) // 4, replace=False))


class Net:
    """MLPRegressor with standardised inputs and outputs, so the weights can be exported."""
    def fit(self, X, y):
        y = y.reshape(len(y), -1)
        constant = X.std(0) == 0                    # an input left out of this dataset
        self.mx, self.sx = X.mean(0), np.where(constant, 1, X.std(0) + 1e-9)
        self.my, self.sy = y.mean(0), y.std(0) + 1e-9
        self.net = MLPRegressor(hidden_layer_sizes=(16, 16), batch_size=512, max_iter=80, early_stopping=True, random_state=0)
        self.net.fit((X - self.mx) / self.sx, np.squeeze((y - self.my) / self.sy))
        self.net.coefs_[0][constant] = 0           # so that whatever Unity passes there changes nothing
        return self

    def predict(self, X):
        out = self.net.predict((X - self.mx) / self.sx).reshape(len(X), -1)
        return np.squeeze(out * self.sy + self.my)


def models():
    return {"tree": DecisionTreeRegressor(max_depth=8, min_samples_leaf=300, random_state=0),
            "forest": RandomForestRegressor(n_estimators=10, max_depth=7, min_samples_leaf=100, random_state=0, n_jobs=-1),
            "neural net": Net()}


def compare(title, y, rows, outputs, baseline=None):
    tr, te = rows & ~test, rows & test
    Y = y.reshape(len(y), -1)
    error = lambda p: np.abs(p.reshape(te.sum(), -1) - Y[te]).mean(0)
    print("\n%s: %d training cells, %d test cells. Mean absolute error:" % (title, tr.sum(), te.sum()))
    print("  %-34s" % "model" + "".join("%15s" % o for o in outputs))
    show = lambda name, e: print("  %-34s" % name + "".join("%15.3f" % v for v in e))
    show("always guess the average", error(np.tile(Y[tr].mean(0), (te.sum(), 1))))
    if baseline:
        show(*baseline(tr, te, error))
    fitted, score = {}, {}
    for name, model in models().items():
        fitted[name] = model.fit(X[tr], y[tr])
        e = error(np.clip(model.predict(X[te]), 0, None))
        show(name, e)
        spread = Y[tr].std(0)
        score[name] = (e[spread > 0] / spread[spread > 0]).mean()   # comparable across units; constants left out
    best = min(score, key=score.get)
    sample = np.random.default_rng(1).choice(np.flatnonzero(te), min(4000, te.sum()), replace=False)

    class Wrap:   # permutation_importance needs an estimator with fit and score
        def fit(self, *a):
            return self

        def score(self, A, b):
            return -np.abs(fitted[best].predict(A).reshape(len(A), -1) - b.reshape(len(A), -1)).mean()

    imp = permutation_importance(Wrap(), X[sample], y[sample], n_repeats=3, random_state=0).importances_mean
    share = np.maximum(imp, 0) / max(np.maximum(imp, 0).sum(), 1e-9)
    print("  best: %s. Share of importance: " % best +
          ", ".join("%s %.0f%%" % (NAMES[i], 100 * share[i]) for i in np.argsort(-share)))
    return best, fitted[best]


def two_inputs(tr, te, error):
    m = DecisionTreeRegressor(max_depth=5, min_samples_leaf=300, random_state=0).fit(X[tr][:, :2], col["tree_density"][tr])
    return "tree, elevation + slope only (old)", error(m.predict(X[te][:, :2]))


# ---- export ----
def floats(a):
    return "new float[] {" + ", ".join("%.7gf" % v for v in np.ravel(a)) + "}"


def emit_tree(t, node, indent, scale):
    pad = "    " * indent
    if t.children_left[node] == -1:
        v = t.value[node][:, 0]
        return [pad + " ".join("o[%d] += %.6gf;" % (i, x * scale) for i, x in enumerate(v))]
    return ([pad + "if (x[%d] <= %.9gf) {" % (t.feature[node], t.threshold[node])] +
            emit_tree(t, t.children_left[node], indent + 1, scale) + [pad + "} else {"] +
            emit_tree(t, t.children_right[node], indent + 1, scale) + [pad + "}"])


def export(method, kind, model, n_out):
    """C# code of `static void <method>(float[] x, float[] o)`, writing n_out values into o."""
    lines = ["    public static void %s(float[] x, float[] o)" % method, "    {"]
    if kind == "neural net":
        w, b = model.net.coefs_, model.net.intercepts_
        lines += ["        float[] a = new float[%d];" % len(model.mx),
                  "        for (int i = 0; i < a.Length; i++) a[i] = (x[i] - %sM[i]) / %sS[i];" % (method, method)]
        for k in range(len(w)):
            last = k == len(w) - 1
            lines += ["        a = Layer(a, %sW%d, %sB%d, %s);" % (method, k, method, k, "false" if last else "true")]
        lines += ["        for (int i = 0; i < %d; i++) o[i] = a[i] * %sOS[i] + %sOM[i];" % (n_out, method, method), "    }"]
        arrays = {"M": model.mx, "S": model.sx, "OM": model.my, "OS": model.sy}
        arrays.update({"W%d" % k: m for k, m in enumerate(w)})
        arrays.update({"B%d" % k: v for k, v in enumerate(b)})
        lines += ["    static readonly float[] %s%s = %s;" % (method, k, floats(v)) for k, v in arrays.items()]
        return lines
    trees = [model.tree_] if kind == "tree" else [e.tree_ for e in model.estimators_]
    lines += ["        for (int i = 0; i < %d; i++) o[i] = 0;" % n_out]
    lines += ["        %s%d(x, o);" % (method, i) for i in range(len(trees))] + ["    }"]
    for i, t in enumerate(trees):
        lines += ["    static void %s%d(float[] x, float[] o)" % (method, i), "    {"]
        lines += emit_tree(t, 0, 2, 1.0 / len(trees)) + ["    }"]
    return lines


rows = np.ones(len(X), bool)
dk, dm = compare("Tree density", col["tree_density"], rows, ["density"], two_inputs)
body = export("Density", dk, dm, 1)
has_species = "has_species" in col
if has_species:
    Y = np.column_stack([col[n] for n in SPECIES])
    forest = (col["has_species"] > 0) & (col["height"] > 0)
    sk, sm = compare("Species shares and height (forested cells)", Y, forest, SPECIES)
    body += export("Species", sk, sm, 4)
else:
    sk = "none"
    body += ["    public static void Species(float[] x, float[] o) { }"]

code = ["// GENERATED by Tools/LearnedVegetation/train_multi.py - do not edit by hand, retrain instead.",
        "// Inputs x: " + ", ".join(NAMES) + ".",
        "// Density(x, o): o[0] = tree density 0..1 (%s)." % dk,
        "// Species(x, o): o = pine, other conifer, broadleaf shares, tree height in metres (%s)." % sk,
        "public static class " + CLASS, "{",
        "    public const bool HasSpecies = %s;" % ("true" if has_species else "false")] + body
if "neural net" in (dk, sk):
    code += ["""    static float[] Layer(float[] a, float[] w, float[] b, bool relu)
    {
        float[] o = new float[b.Length];
        for (int j = 0; j < b.Length; j++)
        {
            float s = b[j];
            for (int i = 0; i < a.Length; i++) s += a[i] * w[i * b.Length + j];
            o[j] = relu && s < 0 ? 0 : s;
        }
        return o;
    }"""]
with open(OUT_CS, "w", newline="\n") as fh:
    fh.write("\n".join(code + ["}"]) + "\n")

# reference answers, to check that the C# gives the same numbers as scikit-learn
idx = np.random.default_rng(2).choice(len(X), 200, replace=False)
ref = {"x": X[idx].tolist(), "density": np.reshape(dm.predict(X[idx]), (200, -1)).tolist()}
if has_species:
    ref["species"] = sm.predict(X[idx]).tolist()
with open(os.path.join(HERE, "reference_predictions.json" if CLASS == "VegetationModel" else "reference_" + CLASS + ".json"), "w") as fh:
    json.dump(ref, fh)
print("\nwrote", os.path.normpath(OUT_CS))
