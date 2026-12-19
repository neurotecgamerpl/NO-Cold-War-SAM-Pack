"""Guard the separate visible-smoke and weather-depth passes."""
from pathlib import Path
import unittest

SRC = Path(__file__).resolve().parents[1] / "src"


class SmokeDepthTests(unittest.TestCase):
    def test_visible_effects_register_their_cloud_depth(self):
        for name, hook in [
            ("Smoke.cs", "root.AddComponent<SmokeDepthShape>()"),
            ("MotorFlame.cs", "jet.gameObject.AddComponent<SmokeDepthShape>()"),
            ("NearRibbon.cs", "line.gameObject.AddComponent<SmokeDepthShape>()"),
        ]:
            with self.subTest(name=name):
                source = (SRC / name).read_text()
                self.assertEqual(source.count(hook), 1)
                self.assertIn("PhysicsLayers.PreCloud", source)

    def test_native_weather_keeps_the_original_scene_depth(self):
        cloud = (SRC / "SmokeCloudPass.cs").read_text()
        self.assertIn("copier.Render(graph,frame,distance,sceneDepth,false", cloud)
        self.assertIn("graph,nearSky,state.distance,state.plume", cloud)

    def test_imported_camera_targets_do_not_need_a_graph_descriptor(self):
        cloud = (SRC / "SmokeCloudPass.cs").read_text()
        self.assertIn("graph.GetRenderTargetInfo(depth)", cloud)
        self.assertNotIn("depth.GetDescriptor(graph)", cloud)
        self.assertNotIn("sceneDepth.GetDescriptor(graph)", cloud)
        layers = (SRC / "SmokeLayers.cs").read_text()
        self.assertNotIn("camera.GetGPUProjectionMatrix()", layers)

    def test_additive_light_preserves_matte(self):
        layers = (SRC / "SmokeLayers.cs").read_text()
        self.assertIn('matte && original.GetInt("_DstBlend") == (int)BlendMode.One', layers)
        self.assertIn("BlendMode.OneMinusSrcAlpha", layers)
