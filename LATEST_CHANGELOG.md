## v2.3.0 (minor)

Changes since v2.2.0:

- Read InsertionOrderMap's live entries through one helper (Claude)
- Remove oldest-first from the insertion-ordered maps in linear time (Claude)
- [patch] Remove dropped elements from a set's index before compacting (Claude)
- Find the slot before changing anything in a set's Remove [patch] (Claude)
- Share UnionWith's snapshot through Enumeration.Detached (Claude)
- Rename UnionWith's snapshot local so it no longer shadows the items field (Claude)
- Read a lazy view of the set in full before UnionWith adds to it [patch] (Claude)
- ci: call the shared Update SDKs workflow instead of the inline script (#168) (matt-edmondson)
- [patch] Report a null key in OrderedMap.AddRange with ParamName "pairs" (#156) (matt-edmondson)
- Test ExceptWith with a lazy view over the same set [patch] (#157) (matt-edmondson)
- Leave an OrderedCollection unchanged when its comparer throws during AddRange [patch] (#160) (matt-edmondson)
- Leave a set unchanged when its comparer throws during IntersectWith, ExceptWith or SymmetricExceptWith [patch] (#163) (matt-edmondson)
- Report a null pair key in ContiguousMap and InsertionOrderMap as "item" or "dictionary" [patch] (#165) (matt-edmondson)

