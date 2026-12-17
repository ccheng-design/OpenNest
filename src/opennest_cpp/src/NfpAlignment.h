#pragma once

namespace nest {
// Shift coordinates where the moving bounding box starts or stops expanding
// the layout. Only emit interior points, since vertices are scored separately.
template<class Emit>
constexpr void visitNfpAlignments(double x, double y, double endX, double endY,
                                 double left, double right, double bottom, double top,
                                 Emit emit) {
    double seen[4] = {};
    int count = 0;
    auto visit = [&](double start, double end, double target) {
        if (!((start < target && target < end) || (end < target && target < start))) return;
        const double t = (target - start) / (end - start);
        for (int i = 0; i < count; ++i)
            if (seen[i] == t) return;
        seen[count++] = t;
        emit(x + t * (endX - x), y + t * (endY - y));
    };
    visit(x, endX, left);
    visit(x, endX, right);
    visit(y, endY, bottom);
    visit(y, endY, top);
}
}
