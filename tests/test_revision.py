"""Verify the shipped mesh sections and the embedded audio source without Unity."""
import gzip
from pathlib import Path
import struct
import unittest
import wave
import xml.etree.ElementTree as ET
import numpy as np

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "assets"


def load(path):
    groups = {}
    with gzip.open(path, 'rb') as stream:
        assert stream.read(4) == b'S75M'
        version, count = struct.unpack('<ii', stream.read(8))
        assert version == 2
        for _ in range(count):
            key = stream.read(stream.read(1)[0]).decode()
            assert key not in groups
            sections, = struct.unpack('<i', stream.read(4))
            groups[key] = []
            for _ in range(sections):
                material, nv, ni = struct.unpack('<iii', stream.read(12))
                vertices = np.frombuffer(stream.read(nv*32), '<f4').reshape(nv, 8)
                indices = np.frombuffer(stream.read(ni*4), '<i4').reshape(-1, 3)
                assert 0 <= material <= 12
                assert np.isfinite(vertices).all() and indices.min() >= 0 and indices.max() < nv
                assert np.max(abs(np.linalg.norm(vertices[:, 3:6], axis=1)-1)) < .002
                groups[key].append((material, vertices[indices, :3]))
        assert not stream.read(1)
    return groups


def blocks(triangles, x, y):
    # A ray parallel to z hits a triangle if the point is inside its xy projection.
    p = triangles[:, :, :2] - [x, y]
    q = np.roll(p, 1, axis=1)
    cross = p[:, :, 0]*q[:, :, 1] - p[:, :, 1]*q[:, :, 0]
    inside = (cross.min(axis=1) >= -1e-8) | (cross.max(axis=1) <= 1e-8)
    return np.any(inside & (abs(cross.sum(axis=1)) > 1e-9))


class ClamShellMesh(unittest.TestCase):
    def test_deployed_height_across_lods(self):
        for path in sorted(ASSETS.glob("shapes*.bin.gz")):
            groups = load(path)
            pieces = [np.vstack([tri for _,tri in groups[key]]) + offset
                      for key,offset in (("CL_Base",(0,0,0)),("CL_Braces",(0,1.47,8.9)),("CL_Mast",(0,1.82,0)),("CL_Hub",(0,35.8,0)),("CL_Array",(0,36.3,1.09)))]
            fixed = np.vstack(pieces[:3]).reshape(-1,3)
            reflector_bottom = pieces[4][:,:,1].min()
            # The mast stays in place. Its outboard handrails must clear the turning head at any azimuth.
            wide = np.hypot(fixed[:,0],fixed[:,2]) > 1.5
            self.assertLess(fixed[wide,1].max(), reflector_bottom - .15)
            geometry = np.vstack(pieces)
            self.assertAlmostEqual(geometry[:,:,1].min(), 0, places=4)
            self.assertAlmostEqual(geometry[:,:,1].max(), 39, places=4)

    def test_wreck_hinges_and_antenna_clearance(self):
        for path in sorted(ASSETS.glob("shapes*.bin.gz")):
            with self.subTest(path=path):
                data=load(path)
                def points(key):
                    return np.vstack([tris for _,tris in data[key]]).reshape(-1,3)
                # The grounded portion contains wheels and the trailer bed.
                self.assertLess(points("CL_Base")[:,1].max(),4)
                mast=points("CL_Mast")
                self.assertGreater(mast[:,1].max(),33)
                braces=points("CL_Braces")
                a=np.deg2rad(59)
                braced_y=1.47+braces[:,1]*np.cos(a)+braces[:,2]*np.sin(a)
                self.assertGreater(braced_y.min(),-.05)
                self.assertLess(braced_y.max(),4)
                head=np.vstack((points("CL_Hub")+(0,33.98,0),
                                points("CL_Array")+(0,34.48,1.09)))
                for yaw in range(0,360,15):
                    az=np.deg2rad(yaw)
                    z=head[:,2]*np.cos(az)-head[:,0]*np.sin(az)
                    slope=min(.04,((1.79+z)/head[:,1]).min())
                    angle=np.pi/2+np.arctan(slope)
                    resting_y=1.82+head[:,1]*np.cos(angle)+z*np.sin(angle)
                    self.assertLess(abs(resting_y.min()),.06)


class RevisionTest(unittest.TestCase):
    def test_adats(self):
        for path in sorted(ASSETS.glob("shapes*.bin.gz")):
            with self.subTest(path=path):
                data=load(path)
                def points(s):
                    return np.vstack([v for _,v in data['AD_'+s]]).reshape(-1,3)
                vehicle=np.vstack([points(k)+offset for k,offset in [
                    ('Hull',(0,0,0)),('Turret',(0,1.82,-.08)),('Cradle',(0,2.02,.24)),('Optics',(0,2.44,.24)),('Rack',(0,2.44,.24)),('Array',(0,2.94,-1.07))]])
                np.testing.assert_allclose(np.ptp(vehicle,axis=0),[2.7,3.8,4.9],atol=.0002)
                self.assertGreater(points('Whips')[:,1].max()+1.82,3.8)
                round_points=points('Round')
                np.testing.assert_allclose(np.ptp(round_points,axis=0),[.5,.5,2.05],atol=.0002)
                body=round_points[(round_points[:,2]>-.4)&(round_points[:,2]<.3),:2]
                self.assertAlmostEqual(2*float(np.linalg.norm(body,axis=1).max()),.15,places=4)
                self.assertLess(float(points('Lid')[:,0].max()),.16)
                tubes=np.vstack([v for _,v in data['AD_Rack']])
                others=np.concatenate([np.vstack([v for _,v in data['AD_'+k]])+shift for k,shift in [
                    ('Turret',(0,-.62,-.32)),('Cradle',(0,-.42,0)),('Optics',(0,0,0)),('Hull',(0,-2.44,-.24))]])
                lid=np.vstack([v for _,v in data['AD_Lid']])+[0,0,1.171]
                self.assertTrue(blocks(lid[lid[:,:,2].min(axis=1)>1.153],0,0))
                self.assertTrue(blocks(lid[lid[:,:,2].max(axis=1)<-1.142],0,0))
                self.assertGreater(np.abs(points('Whips')[:,0]).min(),.42)
                # Compare the full circle swept by the panel with both whips.
                radial=np.linalg.norm(points('Array')[:,[0,2]],axis=1)
                tips=points('Whips')[:,[0,2]]+[0,.99]
                self.assertGreater(np.linalg.norm(tips,axis=1).min(),radial.max())
                for angle in range(-5,81,5):
                    a=np.deg2rad(angle)
                    yz=points('Optics')[:,1:]@np.array([[np.cos(a),-np.sin(a)],[np.sin(a),np.cos(a)]])
                    self.assertTrue(yz[:,0].min()+.62>.18 and yz[:,1].min()+.32>-.09)
                
                for x in (-1.07,-.75,.75,1.07):
                    for y in (-.17,.17):
                        for dx,dy in ((0,0),(.10,0),(-.10,0),(0,.10),(0,-.10)):
                            self.assertFalse(blocks(tubes,x+dx,y+dy))
                            self.assertFalse(blocks(others,x+dx,y+dy))
                        surface=points('Rack')
                        center=surface[(surface[:,2]>1.14) & (np.abs(surface[:,0]-x)<.151) & (np.abs(surface[:,1]-y)<.151)]
                        self.assertGreater(len(center),6)
                        np.testing.assert_allclose(np.mean(np.unique(center,axis=0)[:,:2],axis=0),[x,y],atol=.0002)
    def test_cells(self):
        names = None
        for path in sorted(ASSETS.glob("shapes*.bin.gz")):
            with self.subTest(path=path):
                data = load(path)
                self.assertEqual(len(data), 88)
                if names is None:
                    names = set(data)
                self.assertEqual(names, set(data))
                panel = np.vstack([v for _, v in data['TPS_Array']]).reshape(-1, 3)
                np.testing.assert_allclose(np.ptp(panel,axis=0)[:2],[4.55,7.60],atol=.0001)
                self.assertAlmostEqual(float(panel[:,1].min()),0,places=4)
                self.assertIn(11, [m for m, _ in data['ST_Rack']])
                tube = np.vstack([v for _, v in data['ST_Rack']])
                lid = np.vstack([v for _, v in data['ST_Lid']])
                for u in (-.072, 0, .072):
                    for v in (-.072, 0, .072):
                        self.assertTrue(blocks(lid, u, v))
                        for center in (-1.059, -.617, .617, 1.059):
                            self.assertFalse(blocks(tube, center+u, v))
                self.assertEqual({m for m, _ in data['HK_Round']}, {0, 1, 2, 12})

    def test_clip(self):
        resources = ET.parse(ROOT / "ColdWarSAM.csproj").findall('./ItemGroup/EmbeddedResource')
        self.assertEqual(len(resources), 12)
        files = {r.attrib['LogicalName']: ROOT / r.attrib['Include'] for r in resources}
        self.assertTrue(all(p.is_file() for p in files.values()))
        with wave.open(str(files['S75.StrelaGyro']), 'rb') as f:
            self.assertEqual((f.getnchannels(), f.getframerate(), f.getsampwidth()), (1, 44100, 2))
            y = np.frombuffer(f.readframes(f.getnframes()), '<i2').astype(float) / 32768
        self.assertTrue(.89 < y.size/44100 < .94)
        self.assertEqual((y[0], y[-1]), (0, 0))
        self.assertTrue(.65 < abs(y).max() < .95)
        self.assertGreater(y.std(), .06)


if __name__ == '__main__':
    unittest.main()
