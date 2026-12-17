#include "is2l_sleigh.h"

#include "sleigh.hh"
#include "loadimage.hh"
#include "xml.hh"
#include "architecture.hh"
#include "inject_sleigh.hh"
#include "funcdata.hh"
#include "printlanguage.hh"
#include "capability.hh"

#include <atomic>
#include <chrono>
#include <cstdlib>
#include <cstring>
#include <fstream>
#include <mutex>
#include <sstream>
#include <string>
#if defined(_WIN32)
#include <windows.h>
#include <psapi.h>
#elif defined(__APPLE__)
#include <mach/mach.h>
#else
#include <cstdio>
#include <unistd.h>
#endif

using namespace ghidra;

struct is2l_re_cancel {
	std::atomic<int> flag{0};
};

namespace {

std::once_flag g_ids_once;

void init_ids() {
	std::call_once(g_ids_once, [] {
		AttributeId::initialize();
		ElementId::initialize();
		CapabilityPoint::initializeAll();
	});
}

class HostImage : public LoadImage {
public:
	const is2l_re_host *host = nullptr;
	bool fault = false;
	HostImage() : LoadImage("is2l") {}
	void loadFill(uint1 *ptr, int4 size, const Address &addr) override {
		std::memset(ptr, 0, (size_t)size);
		if (host == nullptr || host->read_bytes == nullptr) { fault = true; return; }
		int got = host->read_bytes(host->user, addr.getOffset(), ptr, (size_t)size);
		if (got < size) fault = true;
	}
	std::string getArchType(void) const override { return "is2l"; }
	void adjustVma(long) override {}
};

void json_escape(std::ostringstream &o, const std::string &s) {
	for (unsigned char c : s) {
		switch (c) {
		case '"': o << "\\\""; break;
		case '\\': o << "\\\\"; break;
		case '\n': o << "\\n"; break;
		case '\t': o << "\\t"; break;
		default:
			if (c < 0x20) { char b[8]; std::snprintf(b, sizeof b, "\\u%04x", c); o << b; }
			else o << (char)c;
		}
	}
}

class JsonAsm : public AssemblyEmit {
public:
	std::string mnem, body;
	void dump(const Address &, const string &m, const string &b) override { mnem = m; body = b; }
};

class JsonPcode : public PcodeEmit {
public:
	std::ostringstream *o = nullptr;
	bool first = true;
	static void var(std::ostringstream &o, const VarnodeData &v) {
		o << "{\"space\":\"";
		json_escape(o, v.space->getName());
		o << "\",\"offset\":" << v.offset << ",\"size\":" << v.size << "}";
	}
	void dump(const Address &, OpCode opc, VarnodeData *out, VarnodeData *vars, int4 n) override {
		if (!first) *o << ",";
		first = false;
		*o << "{\"op\":\"" << get_opname(opc) << "\"";
		if (out != nullptr) { *o << ",\"out\":"; var(*o, *out); }
		*o << ",\"in\":[";
		for (int4 i = 0; i < n; ++i) { if (i) *o << ","; var(*o, vars[i]); }
		*o << "]}";
	}
};

char *dup_out(const std::string &s, size_t *len) {
	char *p = (char *)std::malloc(s.size() + 1);
	if (p == nullptr) return nullptr;
	std::memcpy(p, s.data(), s.size());
	p[s.size()] = 0;
	if (len) *len = s.size();
	return p;
}

void apply_pspec(const char *pspec, ContextInternal &ctx) {
	if (pspec == nullptr || *pspec == 0) return;
	DocumentStorage store;
	Document *doc = store.openDocument(pspec);
	const Element *root = doc->getRoot();
	for (const Element *c : root->getChildren()) {
		if (c->getName() != "context_data") continue;
		for (const Element *cs : c->getChildren()) {
			if (cs->getName() != "context_set") continue;
			for (const Element *s : cs->getChildren()) {
				if (s->getName() != "set") continue;
				std::string nm, val;
				for (int4 i = 0; i < s->getNumAttributes(); ++i) {
					if (s->getAttributeName(i) == "name") nm = s->getAttributeValue(i);
					else if (s->getAttributeName(i) == "val") val = s->getAttributeValue(i);
				}
				if (!nm.empty()) {
					try { ctx.setVariableDefault(nm, (uintm)std::strtoul(val.c_str(), nullptr, 0)); } catch (...) {}
				}
			}
		}
	}
}

}

struct is2l_re_language {
	std::string sla, pspec, cspec;
	HostImage image;
	ContextInternal context;
	Sleigh *trans = nullptr;
	std::mutex lock;
	~is2l_re_language() { delete trans; }
};

namespace {

static uint64_t resident_bytes() {
#if defined(_WIN32)
	PROCESS_MEMORY_COUNTERS pmc;
	if (GetProcessMemoryInfo(GetCurrentProcess(), &pmc, sizeof pmc)) return (uint64_t)pmc.WorkingSetSize;
	return 0;
#elif defined(__APPLE__)
	mach_task_basic_info info;
	mach_msg_type_number_t n = MACH_TASK_BASIC_INFO_COUNT;
	if (task_info(mach_task_self(), MACH_TASK_BASIC_INFO, (task_info_t)&info, &n) == KERN_SUCCESS) return (uint64_t)info.resident_size;
	return 0;
#else
	FILE *f = std::fopen("/proc/self/statm", "r");
	if (f == nullptr) return 0;
	unsigned long long size = 0, rss = 0;
	int ok = std::fscanf(f, "%llu %llu", &size, &rss);
	std::fclose(f);
	return ok == 2 ? (uint64_t)rss * (uint64_t)sysconf(_SC_PAGESIZE) : 0;
#endif
}

struct Run {
	std::chrono::steady_clock::time_point deadline;
	bool timed = false;
	uint32_t max_insn = 0;
	uint64_t mem_base = 0;
	uint64_t mem_cap = 0;
	uint32_t polls = 0;
	Run(const is2l_re_limits *l) {
		if (l != nullptr) {
			if (l->timeout_ms) { timed = true; deadline = std::chrono::steady_clock::now() + std::chrono::milliseconds(l->timeout_ms); }
			max_insn = l->max_instructions;
			if (l->max_memory_mb) { mem_base = resident_bytes(); mem_cap = (uint64_t)l->max_memory_mb << 20; }
		}
	}
	bool over_memory() {
		if (mem_cap == 0 || mem_base == 0) return false;
		if ((++polls & 63) != 0) return false;
		uint64_t now = resident_bytes();
		return now > mem_base && now - mem_base > mem_cap;
	}
	bool over_memory_now() {
		polls = 63;
		return over_memory();
	}
};

is2l_re_status walk(is2l_re_language *lang, const is2l_re_host *host, uint64_t addr, uint32_t count, const is2l_re_limits *limits, is2l_re_cancel *cancel, bool pcode, char **out, size_t *len) {
	if (out) *out = nullptr;
	if (len) *len = 0;
	if (lang == nullptr || host == nullptr || out == nullptr) return IS2L_RE_ERROR;
	if (host->struct_size < sizeof(is2l_re_host) - sizeof(host->reserved)) return IS2L_RE_ERROR;
	Run run(limits);
	is2l_re_status st = IS2L_RE_OK;
	std::lock_guard<std::mutex> g(lang->lock);
	lang->image.host = host;
	std::ostringstream o;
	o << "[";
	AddrSpace *space = lang->trans->getDefaultCodeSpace();
	uint64_t cur = addr;
	for (uint32_t i = 0; i < count; ++i) {
		if (cancel != nullptr && cancel->flag.load()) { st = IS2L_RE_CANCELLED; break; }
		if (run.timed && std::chrono::steady_clock::now() > run.deadline) { st = IS2L_RE_LIMIT; break; }
		if (run.max_insn && i >= run.max_insn) { st = IS2L_RE_LIMIT; break; }
		Address a(space, cur);
		lang->image.fault = false;
		JsonAsm as;
		int4 n = 0;
		std::string err;
		try {
			n = lang->trans->printAssembly(as, a);
		} catch (LowlevelError &e) { err = e.explain; } catch (...) { err = "error"; }
		if (lang->image.fault && err.empty() && n == 0) err = "unreadable";
		if (i) o << ",";
		o << "{\"addr\":" << cur;
		if (!err.empty()) {
			o << ",\"length\":0,\"error\":\"";
			json_escape(o, err);
			o << "\"}";
			if (i == 0) st = IS2L_RE_BAD_ADDRESS;
			break;
		}
		o << ",\"length\":" << n << ",\"mnemonic\":\"";
		json_escape(o, as.mnem);
		o << "\",\"operands\":\"";
		json_escape(o, as.body);
		o << "\"";
		if (pcode) {
			o << ",\"pcode\":[";
			JsonPcode pe;
			pe.o = &o;
			try { lang->trans->oneInstruction(pe, a); } catch (...) {}
			o << "]";
		}
		o << "}";
		cur += (uint64_t)n;
	}
	o << "]";
	lang->image.host = nullptr;
	*out = dup_out(o.str(), len);
	if (*out == nullptr) return IS2L_RE_ERROR;
	return st;
}

class DecodeImage : public LoadImage {
public:
	const is2l_re_host *host;
	is2l_re_cancel *cancel;
	Run *run;
	DecodeImage(const is2l_re_host *h, is2l_re_cancel *c, Run *r) : LoadImage("is2l"), host(h), cancel(c), run(r) {}
	void loadFill(uint1 *ptr, int4 size, const Address &addr) override {
		if (cancel != nullptr && cancel->flag.load()) throw LowlevelError("is2l:cancel");
		if (run->timed && std::chrono::steady_clock::now() > run->deadline) throw LowlevelError("is2l:limit");
		if (run->over_memory()) throw LowlevelError("is2l:limit");
		std::memset(ptr, 0, (size_t)size);
		if (host->read_bytes == nullptr) throw DataUnavailError("unreadable");
		int got = host->read_bytes(host->user, addr.getOffset(), ptr, (size_t)size);
		if (got < size) throw DataUnavailError("unreadable");
	}
	std::string getArchType(void) const override { return "is2l"; }
	void adjustVma(long) override {}
};

class HostArch : public Architecture {
public:
	std::string sla, pspec, cspec;
	const is2l_re_host *host;
	is2l_re_cancel *cancel;
	Run *run;
	HostArch(const std::string &s, const std::string &p, const std::string &c, const is2l_re_host *h, is2l_re_cancel *k, Run *r) : sla(s), pspec(p), cspec(c), host(h), cancel(k), run(r) {}
protected:
	void buildLoader(DocumentStorage &) override { loader = new DecodeImage(host, cancel, run); }
	Translate *buildTranslator(DocumentStorage &) override { return new Sleigh(loader, context); }
	PcodeInjectLibrary *buildPcodeInjectLibrary(void) override { return new PcodeInjectLibrarySleigh(this); }
	void buildTypegrp(DocumentStorage &) override { types = new TypeFactory(this); }
	void buildCoreTypes(DocumentStorage &store) override {
		const Element *el = store.getTag("coretypes");
		if (el != nullptr) { XmlDecode d(this, el); types->decodeCoreTypes(d); return; }
		types->setCoreType("void", 1, TYPE_VOID, false);
		types->setCoreType("bool", 1, TYPE_BOOL, false);
		types->setCoreType("uint1", 1, TYPE_UINT, false);
		types->setCoreType("uint2", 2, TYPE_UINT, false);
		types->setCoreType("uint4", 4, TYPE_UINT, false);
		types->setCoreType("uint8", 8, TYPE_UINT, false);
		types->setCoreType("int1", 1, TYPE_INT, false);
		types->setCoreType("int2", 2, TYPE_INT, false);
		types->setCoreType("int4", 4, TYPE_INT, false);
		types->setCoreType("int8", 8, TYPE_INT, false);
		types->setCoreType("float4", 4, TYPE_FLOAT, false);
		types->setCoreType("float8", 8, TYPE_FLOAT, false);
		types->setCoreType("float10", 10, TYPE_FLOAT, false);
		types->setCoreType("float16", 16, TYPE_FLOAT, false);
		types->setCoreType("xunknown1", 1, TYPE_UNKNOWN, false);
		types->setCoreType("xunknown2", 2, TYPE_UNKNOWN, false);
		types->setCoreType("xunknown4", 4, TYPE_UNKNOWN, false);
		types->setCoreType("xunknown8", 8, TYPE_UNKNOWN, false);
		types->setCoreType("code", 1, TYPE_CODE, false);
		types->setCoreType("char", 1, TYPE_INT, true);
		types->setCoreType("wchar2", 2, TYPE_INT, true);
		types->setCoreType("wchar4", 4, TYPE_INT, true);
		types->cacheCoreTypes();
	}
	void buildCommentDB(DocumentStorage &) override { commentdb = new CommentDatabaseInternal(); }
	void buildStringManager(DocumentStorage &) override { stringManager = new StringManagerUnicode(this, 2048); }
	void buildConstantPool(DocumentStorage &) override { cpool = new ConstantPoolInternal(); }
	void buildContext(DocumentStorage &) override { context = new ContextInternal(); }
	void buildSymbols(DocumentStorage &) override {}
	void buildSpecFile(DocumentStorage &store) override {
		if (!pspec.empty()) store.registerTag(store.openDocument(pspec)->getRoot());
		store.registerTag(store.openDocument(cspec)->getRoot());
		std::istringstream s("<sleigh>" + sla + "</sleigh>");
		store.registerTag(store.parseDocument(s)->getRoot());
	}
	void modifySpaces(Translate *) override {}
	void resolveArchitecture(void) override { archid = "is2l"; }
public:
	void printMessage(const string &) const override {}
};

struct ActionPeek : public ActionGroup {
	static void arm(Action *a, int depth) {
		if (a == nullptr || depth > 64) return;
		a->*(&ActionPeek::breakpoint) |= Action::break_action;
		ActionGroup *g = dynamic_cast<ActionGroup *>(a);
		if (g == nullptr) return;
		for (Action *c : g->*(&ActionPeek::list)) arm(c, depth + 1);
	}
};

bool readable_path(const std::string &p) {
	if (p.empty()) return false;
	std::ifstream f(p, std::ios::binary);
	return (bool)f;
}

is2l_re_status decompile(is2l_re_language *lang, const is2l_re_host *host, uint64_t addr, const char *compiler_spec, const is2l_re_limits *limits, is2l_re_cancel *cancel, char **out, size_t *len) {
	if (out) *out = nullptr;
	if (len) *len = 0;
	if (lang == nullptr || host == nullptr || out == nullptr) return IS2L_RE_ERROR;
	if (host->struct_size < sizeof(is2l_re_host) - sizeof(host->reserved)) return IS2L_RE_ERROR;
	std::string cspec = (compiler_spec != nullptr && *compiler_spec) ? std::string(compiler_spec) : lang->cspec;
	if (!readable_path(cspec)) return IS2L_RE_UNSUPPORTED;
	if (cancel != nullptr && cancel->flag.load()) return IS2L_RE_CANCELLED;
	Run run(limits);
	HostArch arch(lang->sla, lang->pspec, cspec, host, cancel, &run);
	std::string text;
	try {
		DocumentStorage store;
		arch.init(store);
		if (run.max_insn) arch.max_instructions = run.max_insn;
		Address a(arch.getDefaultCodeSpace(), addr);
		Scope *global = arch.symboltab->getGlobalScope();
		Funcdata *fd = global->findFunction(a);
		if (fd == nullptr) {
			char nm[32];
			std::snprintf(nm, sizeof nm, "FUN_%08llx", (unsigned long long)addr);
			fd = global->addFunction(a, nm)->getFunction();
		}
		Action *act = arch.allacts.getCurrent();
		act->reset(*fd);
		ActionPeek::arm(act, 0);
		int4 r;
		while ((r = act->perform(*fd)) < 0) {
			if (cancel != nullptr && cancel->flag.load()) return IS2L_RE_CANCELLED;
			if (run.timed && std::chrono::steady_clock::now() > run.deadline) return IS2L_RE_LIMIT;
			if (run.over_memory()) return IS2L_RE_LIMIT;
		}
		if (run.over_memory_now()) return IS2L_RE_LIMIT;
		if (run.timed && std::chrono::steady_clock::now() > run.deadline) return IS2L_RE_LIMIT;
		std::ostringstream o;
		arch.print->setOutputStream(&o);
		arch.print->docFunction(fd);
		text = o.str();
	} catch (LowlevelError &e) {
		if (e.explain == "is2l:cancel") return IS2L_RE_CANCELLED;
		if (e.explain == "is2l:limit") return IS2L_RE_LIMIT;
		std::string m = "error: " + e.explain;
		*out = dup_out(m, len);
		return IS2L_RE_ERROR;
	} catch (DecoderError &e) {
		return IS2L_RE_BAD_LANGUAGE;
	}
	*out = dup_out(text, len);
	return *out == nullptr ? IS2L_RE_ERROR : IS2L_RE_OK;
}

}

extern "C" {

uint32_t is2l_sleigh_api_version(void) { return IS2L_SLEIGH_API_VERSION; }

is2l_re_status is2l_sleigh_caps(is2l_re_caps *out) {
	if (out == nullptr || out->struct_size < 24) return IS2L_RE_ERROR;
	uint32_t sz = out->struct_size;
	std::memset(out, 0, sz < sizeof(is2l_re_caps) ? sz : sizeof(is2l_re_caps));
	out->struct_size = sz;
	out->version = IS2L_SLEIGH_API_VERSION;
	out->has_disasm = 1;
	out->has_pcode = 1;
	out->has_decompiler = 1;
	out->max_instructions = 1u << 20;
	return IS2L_RE_OK;
}

is2l_re_status is2l_sleigh_open_language(const char *sla_path, const char *pspec_path, const char *cspec_path, is2l_re_language **out) {
	if (out == nullptr) return IS2L_RE_ERROR;
	*out = nullptr;
	if (sla_path == nullptr) return IS2L_RE_BAD_LANGUAGE;
	{
		std::ifstream f(sla_path, std::ios::binary);
		if (!f) return IS2L_RE_BAD_LANGUAGE;
	}
	init_ids();
	is2l_re_language *l = new is2l_re_language();
	try {
		l->trans = new Sleigh(&l->image, &l->context);
		std::string xml = std::string("<sleigh>") + sla_path + "</sleigh>";
		std::istringstream s(xml);
		DocumentStorage store;
		Element *root = store.parseDocument(s)->getRoot();
		store.registerTag(root);
		l->trans->initialize(store);
		apply_pspec(pspec_path, l->context);
		l->sla = sla_path;
		if (pspec_path) l->pspec = pspec_path;
		if (cspec_path) l->cspec = cspec_path;
	} catch (...) {
		delete l;
		return IS2L_RE_BAD_LANGUAGE;
	}
	*out = l;
	return IS2L_RE_OK;
}

void is2l_sleigh_close_language(is2l_re_language *language) { delete language; }

is2l_re_cancel *is2l_sleigh_cancel_new(void) { return new is2l_re_cancel(); }
void is2l_sleigh_cancel_set(is2l_re_cancel *cancel) { if (cancel) cancel->flag.store(1); }
void is2l_sleigh_cancel_free(is2l_re_cancel *cancel) { delete cancel; }

is2l_re_status is2l_sleigh_disasm(is2l_re_language *language, const is2l_re_host *host, uint64_t addr, uint32_t count, const is2l_re_limits *limits, is2l_re_cancel *cancel, char **json_out, size_t *len_out) {
	try { return walk(language, host, addr, count, limits, cancel, false, json_out, len_out); } catch (...) { return IS2L_RE_ERROR; }
}

is2l_re_status is2l_sleigh_pcode(is2l_re_language *language, const is2l_re_host *host, uint64_t addr, uint32_t count, const is2l_re_limits *limits, is2l_re_cancel *cancel, char **json_out, size_t *len_out) {
	try { return walk(language, host, addr, count, limits, cancel, true, json_out, len_out); } catch (...) { return IS2L_RE_ERROR; }
}

is2l_re_status is2l_sleigh_decompile(is2l_re_language *language, const is2l_re_host *host, uint64_t addr, const char *compiler_spec, const is2l_re_limits *limits, is2l_re_cancel *cancel, char **c_out, size_t *len_out) {
	try { return decompile(language, host, addr, compiler_spec, limits, cancel, c_out, len_out); } catch (...) { return IS2L_RE_ERROR; }
}

void is2l_sleigh_free(char *buffer) { std::free(buffer); }

}
