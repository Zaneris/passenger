// C++ as a library of somebody's has it: it throws and catches, by Microsoft's C++ library.
#include <stdexcept>

extern "C" int caught(int n) {
  try {
    if (n > 0)
      throw std::runtime_error("meant");
    return 0;
  } catch (const std::exception &) {
    return 1;
  }
}
