"""Check the explicit Courier REST scope contract against endpoint registrations."""
import json
import re
from pathlib import Path
import unittest

class CourierScopeContractTests(unittest.TestCase):
    def test_each_business_endpoint_has_a_distinct_scope(self):
        root = Path(__file__).resolve().parents[1]
        source = (root / "src/Galago.Courier.Api/Program.cs").read_text()
        contract = json.loads((root / "docs/courier-scope-contract.json").read_text())
        matches = list(re.finditer(r'group\.Map(Get|Post|Put|Delete|Patch)\("([^"]+)"', source))
        actual = []
        for index, match in enumerate(matches):
            end = matches[index + 1].start() if index + 1 < len(matches) else len(source)
            scopes = re.findall(r'RequireAuthorization\("Scope:([^"]+)"\)', source[match.start():end])
            self.assertEqual(1, len(scopes))
            actual.append(dict(method=match.group(1).upper(), route=match.group(2), scope=scopes[0]))
        self.assertEqual(contract["endpoints"], actual)
        self.assertEqual(len(actual), len({item["scope"] for item in actual}))

if __name__ == "__main__":
    unittest.main()
