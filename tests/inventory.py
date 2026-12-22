"""Read cached KSP metadata and optional model hierarchies. Does not load Unity."""
import argparse
import collections
import contextlib
import io
import json
import pathlib
import re
import sys

arg = argparse.ArgumentParser()
arg.add_argument("game", type=pathlib.Path)
arg.add_argument("--mu", type=pathlib.Path, help="optional local io_object_mu folder")
arg.add_argument("--output", type=pathlib.Path, required=True)
opts = arg.parse_args()
game = opts.game.resolve()
gd = game / "GameData"
if game == opts.output.resolve() or game in opts.output.resolve().parents:
    raise ValueError("reports must stay outside KSP")
if opts.mu:
    sys.dont_write_bytecode = True
    sys.path.insert(0, str(opts.mu.resolve()))
    import mu

def fields(text):
    return dict(re.findall(r'^\t\t(\w+) = (.*)$', text, re.M))

def scan_model(file):
    model = mu.Mu()
    with contextlib.redirect_stdout(io.StringIO()):
        model.read(str(file))
    nodes = []
    def visit(node, parents):
        path = parents + (node.transform.name,)
        nodes.append((path, hasattr(node, "collider"), getattr(node.tag_and_layer, "tag", ""),
                      hasattr(node, "renderer")))
        for c in node.children:
            visit(c, path)
    visit(model.obj, ())
    return nodes

data = (gd / "ModuleManager.ConfigCache").read_text(encoding="utf-8-sig")
results = []
examples = []
cache = {}
for block in data.split("\nUrlConfig\n"):
    if "\n\tPART\n" not in block:
        continue
    part = fields(block)
    name = part.get("name", "")
    if name in ("mk1pod_v2", "Mark1Cockpit", "seatExternalCmd", "fuelTank", "bahaVLSQuad", "structuralPanel1", "NMWB"):
        examples.append({k: v for k, v in part.items() if k in ("name", "attachRules", "PhysicsSignificance", "node_stack_bottom", "node_attach")})
    modules = [dict(re.findall(r'^\t\t\t(\w+) = (.*)$', s, re.M))
               for s in re.findall(r'\n\t\tMODULE\n\t\t\{\n(.*?)\n\t\t\}', block, re.S)]
    axes = [(m.get("yawTransformName", "yawTransform"), m.get("pitchTransformName", "pitchTransform"))
            for m in modules if m.get("name") == "ModuleTurret"]
    if not axes:
        continue
    source = re.search(r'^\tparentUrl = (.*)$', block, re.M)[1]
    rules = [v.strip() for v in part["attachRules"].split(",")]
    row = {"name": name, "source": source, "axes": axes, "lockedSurface": rules[3] == "0",
           "missileMount": any(m.get("name") == "MissileTurret" for m in modules),
           "robotic": any(m.get("name", "").startswith(("ModuleCustomTurret","ModuleRobotic")) for m in modules)}
    results.append(row)
    if not opts.mu:
        continue
    models = re.findall(r'\n\t\tMODEL\n\t\t\{\n(.*?)\n\t\t\}', block, re.S)
    meshes = [gd / (path.strip() + ".mu") for m in models
              for path in re.findall(r'^\t\t\tmodel = (.*)$', m, re.M)]
    if not meshes:
        # KSP's legacy compiler calls GetModelPrefabIn(directory), not GetModel(mesh).
        files = list((gd / source).parent.glob('*.mu'))
        meshes = files if len(files)==1 else [(gd / source).parent / part.get("mesh", "model.mu")]
        if len(files)==1 and part.get("mesh", "").lower()!=files[0].name.lower():
            row["directoryModel"] = files[0].name
        if name == "VickersMG" and (gd/"RBO-CP/Assets/VickersMG/VK.mu").is_file():
            # Separate, already-installed RBO-CP model repair. No plugin link.
            meshes = [gd/"RBO-CP/Assets/VickersMG/VK.mu"]
            row["repairCandidate"] = "RBO-CP"
        if not files and name == "bahaCIMS" and source == "BDArmoryExtended/Parts/MissileTurret/part.cfg":
            row["duplicateCandidate"] = True
    nodes = []
    for file in meshes:
        try:
            if gd not in file.resolve().parents:
                raise ValueError("outside GameData")
            if file not in cache:
                cache[file] = scan_model(file)
            nodes.extend(cache[file])
        except Exception as e:
            row.setdefault("errors", []).append(type(e).__name__ + ": " + file.name)
    names = {path[-1] for path, *_ in nodes}
    row["resolved"] = [[y in names, p in names] for y, p in axes]
    row["colliders"] = dict(collections.Counter(
        "noAttach" if tag == "NoAttach" else "pitch" if any(p in path for _, p in axes) else
        "yaw" if any(y in path for y, _ in axes) else "base"
        for path, collider, tag, mesh in nodes if collider))
    row["movingMeshes"] = sum(mesh and any(y in path or p in path for y,p in axes)
                              for path, collider, tag, mesh in nodes)

summary = {"configs":len(results), "axes":sum(len(r["axes"]) for r in results),
           "lockedSurface":sum(r["lockedSurface"] for r in results),
           "uniqueNames":len({r["name"] for r in results}),
           "multiple":sum(len(r["axes"]) > 1 for r in results),
           "missileMounts":sum(r["missileMount"] for r in results),
           "servoOverlap":sum(r["robotic"] for r in results)}
if opts.mu:
    summary.update(modelsRead=len(cache), modelReadErrors=sum("errors" in r for r in results),
        bothAxes=sum(all(pair) for r in results for pair in r["resolved"]),
        oneAxis=sum(sum(pair)==1 for r in results for pair in r["resolved"]),
        noAxis=sum(not any(pair) for r in results for pair in r["resolved"]),
        movingCollider=sum("pitch" in r["colliders"] or "yaw" in r["colliders"] for r in results),
        noAttachableCollider=sum(not (set(r["colliders"])-{"noAttach"}) for r in results))
print(json.dumps(summary))
opts.output.write_text(json.dumps(dict(summary=summary, examples=examples, metadata=results),
                                  ensure_ascii=False, indent=2), encoding="utf-8")
if not results or summary["axes"] != data.count("\n\t\t\tname = ModuleTurret\n"):
    raise SystemExit("Incomplete cache scan")
