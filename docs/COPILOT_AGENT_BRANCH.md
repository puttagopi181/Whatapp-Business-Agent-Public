# Copilot agent branch (`feature/copilot-agent`)

## Architecture

```text
WhatsApp → queue → MessageOrchestrator (persist messages, session expiry only)
                 → SK agent (one loop, AutoInvokeKernelFunctions)
                 → GiftShop plugin (all kernel functions)
                 → optional RAG fallback if LLM totally empty
```

**No intent classifier. No bootstrap. No hardcoded tool pre-calls.**

The model reads kernel function `[Description]` attributes, a **shopping playbooks** system prompt, per-turn context hints, and `get_session_context` (returns `checkoutPhase` + `suggestedTools`).

**44 kernel tools** — discovery, recipient/occasion/budget search, cart, checkout, orders, media, and conversational replies. Multiple SK calls per turn are encouraged.

## Deploy on Render

1. Branch → `feature/copilot-agent`
2. Manual Deploy
3. Switch back to `master` when done

## Test checklist

- [ ] Hi → agent calls `get_shop_overview`, gift shop welcome
- [ ] Father's Day gift → `search_products` on first clear request
- [ ] Cart → checkout → address → COD / Razorpay
- [ ] Thank you / off-topic
- [ ] Start over (`reset_conversation` tool)
