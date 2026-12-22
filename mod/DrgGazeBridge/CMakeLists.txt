cmake_minimum_required(VERSION 3.22)
project(DrgGazeBridgeWorkspace)

# RE-UE4SS is cloned (not vendored) into ./RE-UE4SS at the tag that matches the
# UE4SS installed in the game. See README.md, section "Build".
add_subdirectory(RE-UE4SS)
add_subdirectory(src)
