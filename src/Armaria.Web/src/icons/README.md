# Local icons

Icons Lucide doesn't have, as our own `armaria` icon collection. Each `name.svg` here is imported like a Lucide icon:

```js
import IconName from '~icons/armaria/name';
```

Draw them to match Lucide: a 24×24 `viewBox`, `fill="none"`, `stroke="currentColor"`, `stroke-width="2"`, round caps and joins. No fixed `width`/`height`, so they size from the surrounding text like the rest.
