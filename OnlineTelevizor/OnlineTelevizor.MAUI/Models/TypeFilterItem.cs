using System;
using System.Collections.Generic;
using System.Text;
using OnlineTelevizor.Resources.Strings;

namespace OnlineTelevizor.Models
{
    public class TypeFilterItem : FilterItem
    {
        public override string GUIName
        {
            get
            {
                var res = Name;

                switch (Name)
                {
                    case "*": res = AppResources.FilterAll; break;
                    case "tv": res = "Televizní kanály"; break;
                    case "radio": res = "Rádia"; break;
                }

                return $"{res} ({Count.ToString()})";
            }
        }
    }
}
