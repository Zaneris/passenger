// In the place of lld's COFF/LTO.cpp: what lld asks of LLVM's compiler where an object holds LLVM's bitcode and not machine code.
// The .NET SDK gives none, and that compiler is most of lld's size, so such an object is refused by name. The two classes are
// LLVM's (llvm/LTO/LTO.h), with only what lld calls: its own header would bring the compiler back in.
#include "COFFLinkerContext.h"
#include "llvm/ADT/SmallVector.h"
#include "llvm/Support/Error.h"
#include "llvm/Support/MemoryBufferRef.h"
#include "llvm/Support/StringSaver.h"
#include "llvm/TargetParser/Triple.h"
#include <memory>

namespace llvm::lto {
struct Config {};

class InputFile {
public:
  ~InputFile();
  static Expected<std::unique_ptr<InputFile>> create(MemoryBufferRef object);
};

class LTO {
public:
  static SmallVector<const char *> getRuntimeLibcallSymbols(const Triple &triple);
  static SmallVector<StringRef> getLibFuncSymbols(const Triple &triple, StringSaver &saver);
};

InputFile::~InputFile() {}

Expected<std::unique_ptr<InputFile>> InputFile::create(MemoryBufferRef object) {
  return createStringError(object.getBufferIdentifier() + " holds LLVM bitcode, not machine code: compile it without link-time optimization");
}

SmallVector<const char *> LTO::getRuntimeLibcallSymbols(const Triple &) { return {}; }
SmallVector<StringRef> LTO::getLibFuncSymbols(const Triple &, StringSaver &) { return {}; }
}

// The options of the code that is generated, which lld's own start has registered.
namespace llvm::codegen {
struct RegisterCodeGenFlags {
  RegisterCodeGenFlags();
};
RegisterCodeGenFlags::RegisterCodeGenFlags() {}
}

#include "LTO.h"

// None is ever made: no bitcode comes past InputFile::create.
namespace lld::coff {
BitcodeCompiler::BitcodeCompiler(COFFLinkerContext &ctx) : ctx(ctx) {}
BitcodeCompiler::~BitcodeCompiler() = default;
void BitcodeCompiler::add(BitcodeFile &) {}
std::vector<InputFile *> BitcodeCompiler::compile() { return {}; }
void BitcodeCompiler::setBitcodeLibFuncs(ArrayRef<StringRef>) {}
void BitcodeCompiler::waitForLTOCleanup() {}
}
