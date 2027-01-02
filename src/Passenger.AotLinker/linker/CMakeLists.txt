# In the place of lld/tools/lld/CMakeLists.txt: lld-link alone (main.cpp).
set(LLVM_LINK_COMPONENTS Support TargetParser)
add_lld_tool(lld-link main.cpp)
target_link_libraries(lld-link PRIVATE lldCommon lldCOFF)
