import json, re, xml.etree.ElementTree as ET
from pathlib import Path
v=json.loads(Path("version.json").read_text())["version"]
assert re.fullmatch(r"\d+\.\d+\.\d+",v)
p=ET.parse("Directory.Build.targets").getroot()
assert p.find(".//Version").text==v
assert p.find(".//AssemblyVersion").text==v+".0"
assert p.find(".//FileVersion").text==v+".0"
assert p.find(".//InformationalVersion").text==v
assert f"## {v} " in Path("CHANGELOG.md").read_text()
