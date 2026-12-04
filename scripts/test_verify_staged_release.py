import unittest
from verify_staged_release import verify

class GateTests(unittest.TestCase):
    def fetch(self, path):
        if "/runs?" in path:
            return {"workflow_runs":[{"id":7,"head_branch":"develop","event":"push","conclusion":"success","head_sha":"abc"}]}
        if "/git/commits/" in path:
            return {"tree":{"sha":"tree"}}
        return {"jobs":[{"name":n,"conclusion":"success"} for n in ("validate","build","deploy")]}
    def test_identical_authorized_tree(self):
        self.assertEqual(verify({"productionPromotionAuthorized":True},"tree","push","",self.fetch),(7,"abc"))
    def test_missing_authorization(self):
        with self.assertRaises(ValueError):
            verify({},"tree","push","",self.fetch)
    def test_different_tree(self):
        with self.assertRaises(ValueError):
            verify({"productionPromotionAuthorized":True},"other","push","",self.fetch)
    def test_manual_approval(self):
        with self.assertRaises(ValueError):
            verify({"productionPromotionAuthorized":True},"tree","workflow_dispatch","false",self.fetch)
    def test_failed_deploy(self):
        def failed(path):
            if "/jobs?" in path:
                return {"jobs":[{"name":"deploy","conclusion":"failure"}]}
            return self.fetch(path)
        with self.assertRaises(ValueError):
            verify({"productionPromotionAuthorized":True},"tree","push","",failed)
