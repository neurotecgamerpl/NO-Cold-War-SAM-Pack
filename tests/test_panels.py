"""Cabin clearance and attachment checks on the packed artwork."""
import unittest
import numpy as np
from test_revision import ASSETS, load


def points(data,key):
    return np.unique(np.vstack([v for _,v in data[key]]).reshape(-1,3),axis=0)


class PanelAnimation(unittest.TestCase):
    def test_articulated_panel(self):
        for path in sorted(ASSETS.glob('shapes*.bin.gz')):
            with self.subTest(path=path):
                data=load(path)
                panel=points(data,'MPQ_Panel')
                rod=points(data,'MPQ_Link')
                np.testing.assert_allclose([rod[:,2].min(),rod[:,2].max()],[0,1],atol=1.e-6)
                np.testing.assert_allclose(np.linalg.norm(rod[:,:2],axis=1),.05,atol=1.e-5)
                pads=np.array([(1.12*side,h,-.19) for side in (-1,1) for h in (1.46,0,-1.46)])
                feet=np.array([(x*side,y,z) for side in (-1,1)
                               for x,y,z in ((.91,1.68,-1.30),(.86,1.60,-.98),(.76,1.14,1.38))])
                for pad in pads:
                    nearby=panel[np.all(np.abs(panel-pad)<(.13,.09,.115),axis=1)]
                    self.assertTrue(len(nearby)>3)
                    self.assertTrue(np.all(nearby.min(axis=0)<pad) and np.all(pad<nearby.max(axis=0)))
                for deg in np.arange(-8,85.01,.5):
                    a=np.deg2rad(deg)
                    c,s=np.cos(a),np.sin(a)
                    rot=np.array([[1.,0.,0.],[0.,c,-s],[0.,s,c]])
                    pos=np.array([0.,3.,1.24])
                    p=panel@rot+pos
                    # Slot over the forward housing, clearance above the rear cabinet.
                    self.assertGreater(p[:,1].min(),1.21)
                    self.assertFalse(np.any((p[:,2]<.67)&(p[:,1]<1.735)))
                    ends=pads@rot+pos
                    axes=ends-feet
                    lengths=np.linalg.norm(axes,axis=1)[:,None]
                    self.assertGreater(lengths.min(),.2)
                    local=(feet+axes/lengths*(lengths*rod[:,2].max())-pos)@rot.T
                    np.testing.assert_allclose(local,pads,atol=1.e-6)

    def test_tps_tilt_and_supports(self):
        for path in sorted(ASSETS.glob('shapes*.bin.gz')):
            with self.subTest(path=path):
                data=load(path)
                top=points(data,'TPS_Array')
                # The centre of the outer rail at the ends defines the actual tilt.
                edge=top[(np.abs(top[:,0]-2.1)<.0002)&(top[:,1]<5.8)]
                self.assertEqual(len(edge),4)
                start=edge[edge[:,1]<1].mean(axis=0)
                end=edge[edge[:,1]>5].mean(axis=0)
                delta=end-start
                self.assertAlmostEqual(np.degrees(np.arctan2(-delta[2],delta[1])),10,places=3)
                # The header is level, the two tips are directly above the rods.
                head=top[(top[:,1]>5.898)&(top[:,1]<6.52)&(np.abs(top[:,0])>1.82)]
                self.assertEqual(len(head),16)
                for x in (-1,1):
                    rail=head[head[:,0]*x>0]
                    self.assertLess(float(np.ptp(rail[:,2])),.126)
                    np.testing.assert_allclose([rail[:,1].min(),rail[:,1].max()],[5.9015,6.5165],atol=.0001)
                    tip=top[(top[:,1]>6.52)&(top[:,0]*x>0)]
                    self.assertLess(float(np.ptp(tip[:,2])),.105)
                    self.assertAlmostEqual(float(tip[:,1].max()),7.6,places=4)
                    # Lower and upper pins plus intermediate collars on both rear supports.
                    tilt=np.radians(10.)
                    a=np.array([.888*x,.329,-1.69])
                    b=np.array([.913*x,.66+3.293*np.cos(tilt)-.638*np.sin(tilt),
                                  .23-.638*np.cos(tilt)-3.293*np.sin(tilt)])
                    for k in (0,.055,.8,.93,1):
                        centre=a+(b-a)*k
                        r=np.linalg.norm(top-centre,axis=1)
                        self.assertGreater((r<.18).sum(),5)

    def test_tps_full_rotation(self):
        for path in sorted(ASSETS.glob('shapes*.bin.gz')):
            with self.subTest(path=path):
                data=load(path)
                top=points(data,'TPS_Array')
                deck=points(data,'TPS_Deck')
                self.assertAlmostEqual(float(deck[:,1].max()),.916,places=4)
                self.assertGreaterEqual(float(top[:,1].min())+.916,float(deck[:,1].max())-.0001)
                # Rotation preserves y. The rectangular foot sits centrally on the circular base.
                foot=top[top[:,1]<.001]
                np.testing.assert_allclose(foot.mean(axis=0),[0,0,0],atol=1.e-5)
                ring=deck[deck[:,1]>.915]
                np.testing.assert_allclose(ring.mean(axis=0),[0,.916,0],atol=1.e-5)
                self.assertGreater(float(np.ptp(foot[:,0])),1.66)
