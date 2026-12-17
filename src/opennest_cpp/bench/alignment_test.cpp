#include "../src/NfpAlignment.h"
constexpr bool testAlignment() {
    int n = 0;
    double best = 100;
    // A 2x2 part on x+y=10 around a 6x6 layout. Both vertices cost
    // 72 square units, but shifts (4,6) and (6,4) cost only 48.
    nest::visitNfpAlignments(0,10,10,0,0,4,0,4,[&](double x,double y){
        ++n;
        double area = (x+2)*(y+2);
        if (area < best) best = area;
    });
    if (n != 2 || best != 48) return false;
    auto count = [&](double,double){ ++n; };
    nest::visitNfpAlignments(8,8,0,0,4,4,4,4,count);
    nest::visitNfpAlignments(1,1,1,1,1,1,1,1,count);
    nest::visitNfpAlignments(0,0,0,8,0,0,2,6,count);
    nest::visitNfpAlignments(8,0,0,0,2,6,0,0,count);
    return n == 7;
}
static_assert(testAlignment());
