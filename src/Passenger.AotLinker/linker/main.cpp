// lld-link and nothing else of lld's: its other linkers would make the program larger, and no Windows program needs them.
// C++, as lld can be called from nothing else.
#include "lld/Common/Driver.h"
#include "llvm/Support/InitLLVM.h"
#include "llvm/Support/raw_ostream.h"

LLD_HAS_DRIVER(coff)

namespace lld {
// lld's own program ends by it too: without the cleaning up that only a program going on needs.
int unsafeLldMain(llvm::ArrayRef<const char *> args, llvm::raw_ostream &out, llvm::raw_ostream &err, llvm::ArrayRef<DriverDef> drivers, bool exitEarly);
}

int main(int count, char **given) {
  llvm::InitLLVM started(count, given);
  return lld::unsafeLldMain(llvm::ArrayRef<const char *>(given, count), llvm::outs(), llvm::errs(), {{lld::WinLink, &lld::coff::link}}, true);
}
