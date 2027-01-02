using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator
{
    [Serializable]
    public sealed class ModalTransitionAnimationContainer
    {
        [SerializeField] private List<TransitionAnimation> _enterAnimations = new List<TransitionAnimation>();
        [SerializeField] private List<TransitionAnimation> _exitAnimations = new List<TransitionAnimation>();

        public List<TransitionAnimation> EnterAnimations => _enterAnimations;
        public List<TransitionAnimation> ExitAnimations => _exitAnimations;

        internal ITransitionAnimation GetAnimation(bool enter, string partnerTransitionIdentifier)
        {
            var anims = enter ? _enterAnimations : _exitAnimations;
            var anim = anims.FirstOrDefault(x => x.IsValid(partnerTransitionIdentifier));
            var result = anim?.GetAnimation();
            return result;
        }

        [Serializable]
        public sealed class TransitionAnimation
        {
            [SerializeField] private string _partnerModalIdentifierRegex;

            [SerializeField] private AnimationAssetType _assetType;

            [SerializeField] [EnabledIf(nameof(_assetType), (int)AnimationAssetType.MonoBehaviour)]
            private TransitionAnimationBehaviour _animationBehaviour;

            [SerializeField] [EnabledIf(nameof(_assetType), (int)AnimationAssetType.ScriptableObject)]
            private TransitionAnimationObject _animationObject;

            private Regex _partnerSheetIdentifierRegexCache;

            public string PartnerModalIdentifierRegex
            {
                get => _partnerModalIdentifierRegex;
                set
                {
                    _partnerModalIdentifierRegex = value;
                    _partnerSheetIdentifierRegexCache = null;
                }
            }

            public AnimationAssetType AssetType
            {
                get => _assetType;
                set => _assetType = value;
            }

            public TransitionAnimationBehaviour AnimationBehaviour
            {
                get => _animationBehaviour;
                set => _animationBehaviour = value;
            }

            public TransitionAnimationObject AnimationObject
            {
                get => _animationObject;
                set => _animationObject = value;
            }

            internal bool IsValid(string partnerModalIdentifier)
            {
                var hasAnimation = _assetType switch
                {
                    AnimationAssetType.MonoBehaviour => _animationBehaviour != null,
                    AnimationAssetType.ScriptableObject => _animationObject != null,
                    _ => throw new ArgumentOutOfRangeException()
                };
                if (!hasAnimation)
                {
                    return false;
                }

                // Without a pattern, the animation matches even if the partner has no identifier.
                if (string.IsNullOrEmpty(_partnerModalIdentifierRegex))
                {
                    return true;
                }
                
                if (string.IsNullOrEmpty(partnerModalIdentifier))
                {
                    return false;
                }

                if (_partnerSheetIdentifierRegexCache == null)
                {
                    _partnerSheetIdentifierRegexCache = new Regex(_partnerModalIdentifierRegex);
                }

                return _partnerSheetIdentifierRegexCache.IsMatch(partnerModalIdentifier);
            }

            internal ITransitionAnimation GetAnimation()
            {
                switch (_assetType)
                {
                    case AnimationAssetType.MonoBehaviour:
                        return _animationBehaviour;
                    case AnimationAssetType.ScriptableObject:
                        return Object.Instantiate(_animationObject);
                    default:
                        throw new ArgumentOutOfRangeException();
                }
            }
        }
    }
}