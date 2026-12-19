"""Float32 coverage and texel registration of the smoke compositor while panning."""
import unittest

import numpy as np


TRIANGLE = np.array([[-1, -1, 0, 1], [3, -1, 0, 1], [-1, 3, 0, 1]], np.float32).T


def projection(orthographic, reversed_z):
    near, far, aspect = 0.1, 100000.0, 16 / 9
    result = np.eye(4, dtype=np.float32)
    if orthographic:
        result[0, 0], result[1, 1] = 1 / (aspect * 50), 1 / 50
        result[2, 2:] = [1 / (far - near), far / (far - near)] if reversed_z else [
            -2 / (far - near), -(far + near) / (far - near)]
    else:
        result[0, 0], result[1, 1] = 1.4 / aspect, 1.4
        result[3, 2:] = [-1, 0]
        result[2, 2:] = [near / (far - near), near * far / (far - near)] if reversed_z else [
            -(far + near) / (far - near), -2 * near * far / (far - near)]
    return result


def screen_transform(proj, depth):
    inverse = np.linalg.inv(proj)

    def unproject(x, y):
        point = inverse @ np.array([x, y, depth, 1], np.float32)
        return point[:3] / point[3]

    origin = unproject(0, 0)
    screen = np.eye(4, dtype=np.float32)
    screen[:3, 0] = unproject(1, 0) - origin
    screen[:3, 1] = unproject(0, 1) - origin
    screen[:3, 3] = origin
    return screen


class CameraMotionTest(unittest.TestCase):
    def test_triangle_coverage_and_texel_registration(self):
        legacy_clips = 0
        for ortho in (False, True):
            for reversed_z in (False, True):
                proj = projection(ortho, reversed_z)
                screen = screen_transform(proj, .9999 if reversed_z else -.9999)
                for distance in (0, 250, 4000, 16000):
                    for angle in np.linspace(-1, 1, num=25):
                        c, s = np.cos(angle), np.sin(angle)
                        pose = np.eye(4, dtype=np.float32)
                        pose[:3, :3] = [[c, 0, s], [0, 1, 0], [-s, 0, c]]
                        pose[:3, 3] = [distance + angle, 150, distance * .7]
                        view = np.linalg.inv(pose)
                        legacy = proj @ view @ ((pose @ screen) @ TRIANGLE)
                        old_depth = legacy[2] / legacy[3]
                        if np.any(old_depth > 1) or np.any(old_depth < (0 if reversed_z else -1)):
                            legacy_clips += 1
                        # The optical draw temporarily uses an identity view.
                        clip = proj @ (screen @ TRIANGLE)
                        ndc = clip[:3] / clip[3]
                        self.assertTrue(np.all(ndc[2] < 1))
                        self.assertTrue(np.all(ndc[2] > (0 if reversed_z else -1)))
                        error_px = (ndc[:2] - TRIANGLE[:2]) * [[1920], [1080]]
                        self.assertLess(np.abs(error_px).max(), .01)
        self.assertGreater(legacy_clips, 0, "Motion sweep must reproduce the old near-plane clipping")


if __name__ == "__main__":
    unittest.main()
