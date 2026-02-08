# ImageDownscaler – Performance Results

## Overview
This document reports the performance results of the WinForms application **ImageDownscaler**, developed to downscale images using a custom algorithm without relying on GDI resizing functions or Bitmap.GetPixel/SetPixel.

The application supports:
- Sequential and parallel implementations of the downscaling algorithm
- Progress dialog with cancellation during resizing
- Weighted-average (box) downscaling algorithm
- Bonus: Bicubic interpolation algorithm selectable from the UI

---

## Test Setup

- **Test image:** AG1121.jpg  
- **Original size:** 25000 x 15000  
- **Algorithms:**
  - WeightedAverageBox (area / box resampling)
  - Bicubic interpolation (4×4 separable kernel, bonus)


---

## Factor = 10%

| Sample   | Image Size (WxH) | Sequential (ms) | Parallel (ms) |
|----------|------------------|-----------------|---------------|
| Full     | 6250 x 3750      | 1098            | 1054          |
| Half     | 3125 x 1875      | 62              | 27            |
| Quarter  | 1562 x 937       | 20              | 8             |

---

| Sample   | Image Size (WxH) | Sequential (ms) | Parallel (ms) |
|----------|------------------|-----------------|---------------|
| Full     | 6250 x 3750      | 918             | 884           |
| Half     | 3125 x 1875      | 18              | 11            |
| Quarter  | 1562 x 937       | 6               | 4             |


## Factor = 25%

| Sample   | Image Size (WxH) | Sequential (ms) | Parallel (ms) |
|----------|------------------|-----------------|---------------|
| Full     | 6250 x 3750      | 1210            | 1063          |
| Half     | 3125 x 1875      | 83              | 32            |
| Quarter  | 1562 x 937       | 22              | 8             |

---
| Sample   | Image Size (WxH) | Sequential (ms) | Parallel (ms) |
|----------|------------------|-----------------|---------------|
| Full     | 6250 x 3750      | 1162            | 949           |
| Half     | 3125 x 1875      | 87              | 37            |
| Quarter  | 1562 x 937       | 24              | 9             |

## Factor = 50%
| Sample   | Image Size (WxH) | Sequential (ms) | Parallel (ms) |
|----------|------------------|-----------------|---------------|
| Full     | 6250 x 3750      | 1207            | 969           |
| Half     | 3125 x 1875      | 158             | 41            |
| Quarter  | 1562 x 937       | 34              | 13            |

---
| Sample   | Image Size (WxH) | Sequential (ms) | Parallel (ms) |
|----------|------------------|-----------------|---------------|
| Full     | 6250 x 3750      | 2152            | 1122          |
| Half     | 3125 x 1875      | 314             | 106           |
| Quarter  | 1562 x 937       | 84              | 24            |

