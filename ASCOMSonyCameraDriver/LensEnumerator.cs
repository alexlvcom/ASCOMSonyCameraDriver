using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Collections;

namespace ASCOM.SonyMirrorless
{
    public class LensEnumerator : SonyCommon
    {
        public ArrayList Lenses
        {
            get
            {
                ArrayList result = new ArrayList
                {
                    new Lens(new LensInfo
                    {
                        Id = DriverCommon.Sony50150NearInfinity,
                        Manufacturer = "Sony",
                        Model = "FE 50-150mm F2 GM at 150 mm (near infinity)"
                    }),
                    new Lens(new LensInfo
                    {
                        Id = DriverCommon.Sony400NearInfinity,
                        Manufacturer = "Sony",
                        Model = "FE 400mm F4.5 GM OSS (near infinity)"
                    })
                };
                UInt32 count = GetLensCount();
                LensInfo lens = new LensInfo();

                for (UInt32 iter = 0; iter < count; iter++)
                {
                    UInt32 hr = GetLensInfo(iter, ref lens);

                    if (hr == 0)
                    {
                        result.Add(new Lens(lens));
                    }
                }

                return result;
            }
        }
    }
}
