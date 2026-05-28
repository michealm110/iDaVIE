CXX ?= g++
CXXFLAGS ?= -std=c++17 -Wall -Wextra -pedantic -O2 -g
CPPFLAGS ?= -Iinclude
LDFLAGS ?=

BUILD_DIR := build

.PHONY: all test clean

all: $(BUILD_DIR)/libidv_fits_lite_plugin.so $(BUILD_DIR)/libidv_stats_plugin.so $(BUILD_DIR)/plugin_harness

$(BUILD_DIR):
	mkdir -p $(BUILD_DIR)

$(BUILD_DIR)/libidv_fits_lite_plugin.so: src/fits_lite_plugin.cpp include/idv_plugin_abi.h | $(BUILD_DIR)
	$(CXX) $(CPPFLAGS) $(CXXFLAGS) -fPIC -shared $< -o $@

$(BUILD_DIR)/libidv_stats_plugin.so: src/stats_plugin.cpp include/idv_plugin_abi.h | $(BUILD_DIR)
	$(CXX) $(CPPFLAGS) $(CXXFLAGS) -fPIC -shared $< -o $@

$(BUILD_DIR)/plugin_harness: tests/plugin_harness.cpp include/idv_plugin_abi.h | $(BUILD_DIR)
	$(CXX) $(CPPFLAGS) $(CXXFLAGS) $< -ldl -o $@

test: all
	$(BUILD_DIR)/plugin_harness ../../Data/SampleData/test_volume.fits $(BUILD_DIR)/libidv_fits_lite_plugin.so $(BUILD_DIR)/libidv_stats_plugin.so

clean:
	rm -rf $(BUILD_DIR)
