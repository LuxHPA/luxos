// The initializer of the pages: Blazor runs it once when they start.

import { applyTheme } from './theme.js';
import './controls.js';

// The theme in force is applied before the pages start, and the controls of the design library take their keys.
applyTheme();
